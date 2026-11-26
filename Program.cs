using System.Net.Http.Json;
using System.Text.Json.Nodes;

var repoRoot = args.Length > 0 ? args[0] : ".";
var http = new HttpClient { BaseAddress = new Uri("http://localhost:11434"), Timeout = TimeSpan.FromMinutes(10) };

var tools = JsonNode.Parse("""
[
  { "type": "function", "function": {
      "name": "list_files",
      "description": "List C# files in the repository (relative paths).",
      "parameters": { "type": "object", "properties": {} } } },
    { "type": "function", "function": {
      "name": "search_text",
      "description": "Find an exact pattern substring(not regex, |)",
      "parameters": { "type": "object",
        "properties": { "pattern": { "type": "string" } },
        "required": ["pattern"] } } },
  { "type": "function", "function": {
      "name": "read_file",
      "description": "Read a file's content by relative path from list_files.",
      "parameters": { "type": "object",
        "properties": { "path": { "type": "string" } },
        "required": ["path"] } } }
]
""")!;

var messages = new JsonArray {
    new JsonObject { ["role"] = "system", ["content"] = "You are a code investigator. Use tools to read only the files you need." },
    new JsonObject { ["role"] = "user", ["content"] = "Find where input validation logic is handled in this repo and explain briefly." },
};
int totalPrompt = 0;   

for (int turn = 1; turn <= 15; turn++)
{
    var request = new JsonObject {
        ["model"] = "qwen2.5:7b",
        ["messages"] = messages.DeepClone(),
        ["tools"] = tools.DeepClone(),
        ["stream"] = false,
        ["options"] = new JsonObject { ["num_ctx"] = 16384, ["temperature"] = 0},
    };

    var res = await http.PostAsJsonAsync("/api/chat", request);
    res.EnsureSuccessStatusCode();
    var body = JsonNode.Parse(await res.Content.ReadAsStringAsync())!;

    var prompt = body["prompt_eval_count"]?.GetValue<int>() ?? 0;
    var output = body["eval_count"]?.GetValue<int>() ?? 0;
    Console.WriteLine($"--- Turn {turn}: prompt={prompt} output={output} historyChars={messages.ToJsonString().Length}");

    var assistant = body["message"]!;

    // TODO 1: In assistant["content"] ra màn hình (nếu không rỗng).
    var content = assistant["content"]?.GetValue<string>();
    if (!string.IsNullOrEmpty(content)) Console.WriteLine(content);
    // TODO 2: Thêm assistant message vào `messages`, giữ nguyên cả tool_calls. (Gợi ý: DeepClone)
    messages.Add(assistant.DeepClone());
    // TODO 3: Lấy assistant["tool_calls"]. Nếu null hoặc rỗng → model không gọi tool nữa → break.
    var toolCalls = assistant["tool_calls"] as JsonArray;
    totalPrompt += prompt;
    if (toolCalls == null || toolCalls.Count == 0) break;
    // TODO 4: Với mỗi tool call: đọc function.name và function.arguments, in "[tool] name args",
    //         gọi RunTool, rồi thêm message { role = "tool", tool_name = name, content = kết quả } vào `messages`.
    foreach(var call in toolCalls)
    {
        var name = call["function"]["name"].GetValue<string>();
        var x = RunTool(name, call["function"]["arguments"]);
        messages.Add(new JsonObject { ["role"] = "tool", ["tool_name"] = name, ["content"] = x });
        Console.WriteLine($"[tool] {name} {call["function"]["arguments"]}");
    }
    
    // TODO 5: Cộng dồn `prompt` qua các turn để điền cột "Tổng prompt" trong bảng.
    
}
Console.WriteLine($"Tổng prompt: {totalPrompt}"); 
string RunTool(string name, JsonNode? args)
{
    try {
        return name switch {
            "list_files" => string.Join("\n", Directory
                .EnumerateFiles(repoRoot, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains("\\bin\\") && !f.Contains("\\obj\\"))
                .Select(f => Path.GetRelativePath(repoRoot, f).Replace('\\', '/'))), // dùng '/' để model không sinh JSON hỏng vì '\'
            "read_file" => ReadWithLimit(Path.Combine(repoRoot, args!["path"]!.GetValue<string>()), 15),
            "search_text" => string.Join("\n", SearchText(args!["pattern"]!.GetValue<string>())),
            _ => $"Unknown tool {name}",
            
        };
    } catch (Exception ex) { return $"Error: {ex.Message}"; }
}

// B3: cắt thì phải báo cho model biết, nếu không nó tưởng đã đọc đủ file.
string ReadWithLimit(string path, int maxLines)
{
    var lines = File.ReadAllLines(path);
    var shown = string.Join("\n", lines.Take(maxLines));
    return lines.Length > maxLines
        ? shown + $"\n[TRUNCATED: showing first {maxLines} of {lines.Length} lines. The rest of the file was NOT shown.]"
        : shown;
}

List<string> SearchText(string pattern)
{
    var result = new List<string>();
    var files = Directory.EnumerateFiles(repoRoot, "*.cs", SearchOption.AllDirectories);

    foreach (var filePath in files)
    {
        var formattedFilePath = Path.GetRelativePath(repoRoot, filePath).Replace('\\', '/');
        var lines = File.ReadAllLines(filePath);
        var lineNumber = 1;
        foreach(var line in lines)
        {
            if (line.Contains(pattern)) result.Add($"{formattedFilePath}:{lineNumber}:{line}");
            lineNumber++;
        }
    }
    if (result.Count() == 0) result.Add($"No matches for {pattern} . Try a single, shorter keyword."); 
    if (result.Count() > 20)
    {
        result = result.Take(20).ToList();
        result.Add("[TRUNCATED: ...]");
    }
    return result;
}
