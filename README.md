# MiniAgent

A minimal coding agent in C#/.NET 10 that writes its own tool-use loop against a local LLM (Ollama, `qwen2.5:7b`) using plain `HttpClient`, no agent framework.

Given a question about a codebase, the agent explores it with three tools, `list_files`, `read_file` and `search_text`, and reports token usage per turn.

## Run

```powershell
ollama pull qwen2.5:7b
dotnet run -- <path-to-a-csharp-repo>
```

## What it demonstrates

- The agent loop: call model, run requested tools, append results, repeat until the model stops calling tools.
- The model is stateless: the full history is resent every turn, so cost grows cumulatively.
- Tool output design matters more than tool count.

## Experiments (same question, 6 runs)

| Run | Change | Turns | Total prompt tokens |
|---|---|---|---|
| A | baseline | 3 | 1482 |
| B | file read limit | 3 | 1276 |
| B3 | truncate at 15 lines + `[TRUNCATED]` notice | 3 | 1096 |
| C1 | `search_text` with a path bug | 10 | 7718 |
| C2 | `search_text`, still broken | 11 | 9914 |
| C3 | `search_text` fixed, explicit "no matches" message | 5 | 2363 |

## Findings

1. **Silent truncation makes the model overconfident.** Reading only the first 15 lines without saying so led to a confident but wrong summary. Adding a `[TRUNCATED]` notice reduced, but did not eliminate, hallucination.
2. **A failing tool multiplies cost.** A broken `search_text` returned errors the model could not act on, so it guessed and retried: 4x the tokens of the fixed version for the same question.
3. **Tools must report all three states:** results, no results, truncated. Empty or opaque output makes small models improvise.
4. **Silent failures in the harness are dangerous.** Qwen emitted invalid JSON for Windows paths containing `\`; Ollama dropped the tool call and the loop ended without any error. Normalising paths to `/` fixed it.
5. **More tools is not automatically better.** Even when working, `search_text` cost more than plain `read_file` because the 7B model picked a poor keyword.

## Limitations

- 7B local model: weak tool selection and keyword choice.
- `search_text` is a literal substring match, with no regex.
- Tested on one small sample repo and one question.
