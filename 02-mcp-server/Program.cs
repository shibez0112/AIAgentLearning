using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

var builder = Host.CreateApplicationBuilder(args);
// stdio: stdout dành cho JSON-RPC, mọi log phải ra stderr
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly();
await builder.Build().RunAsync();

[McpServerToolType]
public static class RepoTools
{
    // Thư mục repo được truyền qua biến môi trường khi đăng ký server
    static readonly string Root = Path.GetFullPath(
        Environment.GetEnvironmentVariable("REPO_ROOT") ?? ".");

    [McpServerTool(Name = "list_files"), Description("List all .cs files in the repository as relative paths, one per line (bin/obj excluded). Use this to get an overview of the project structure or to find a valid path for read_file. To find code by keyword, prefer search_text")]
    public static string ListFiles()
    {
        var excluded = new[] { "bin", "obj" };
        // TODO 1: trả về danh sách file .cs, đường dẫn tương đối, dùng '/' thay '\'
        var fileList = Directory.GetFiles(Root, "*.cs", SearchOption.AllDirectories)
        .Where(file => 
        {
            string relativePath = Path.GetRelativePath(Root, file);
            string[] pathSegments = relativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            
            return !pathSegments.Any(segment => 
                excluded.Contains(segment, StringComparer.OrdinalIgnoreCase));
        })
        .Select(path => Path.GetRelativePath(Root, path).Replace('\\', '/')).ToList();
        if (!fileList.Any()) return "No .cs files found under the repository root (bin/obj excluded).";
        return string.Join("\n", fileList);

    }

    [McpServerTool(Name = "read_file"), Description("Read the content of the file. Use this to get the content of the file from starting line to max lines with the format line number : text. To find if the files are exists, please use list_files.If [TRUNCATED], please use again with new start_line")]
    public static string ReadFile(
        [Description("Path relative to the repo root, as returned by list_files")] string path,
        [Description("1-based line to start from")] int start_line = 1,
        [Description("Maximum number of lines to return")] int max_lines = 200)
    {
        // TODO 2: trả về các dòng kèm số dòng ("12: code..."),
        //         nếu còn dòng phía sau thì thêm dòng [TRUNCATED: ...] nói rõ cách đọc tiếp
        var result = new List<string>();
        if (start_line < 1 || max_lines <= 0)
        {
            return "Start line cant be smaller than 1 or max lines cant be smaller than 0";
        }
        if (!File.Exists(Path.Combine(Root, path)))
        {
            return "File not exists. Use list_files to find the file again.";
        } 
        var all = File.ReadAllLines(Path.Combine(Root, path));
        var lines = all.Skip(start_line-1).Take(max_lines);
        var count = start_line-1;
        if (start_line > all.Length)
        {
            return $"Start line can't be bigger than the number of line in the file. The file has {all.Length} lines";
        }
        
        
        foreach(var line in lines)
        {
            count++;

            result.Add($"{count} :{line}");
        }

        if (all.Length > start_line-1+result.Count)
        {
            result.Add($"[TRUNCATED: showing lines {start_line}-{count} of {all.Length}. Call read_file with start_line={count + 1} to read more.]");
        }
        // TODO 4: gọi ResolveSafe(path) trước khi đọc
        return string.Join("\n", result);
    }

    [McpServerTool(Name = "search_text"), Description("TODO 3")]
    public static string SearchText(
        [Description("Literal text to search for (case-insensitive)")] string query,
        [Description("Maximum number of matching lines to return")] int max_results = 30)
    {
        // TODO 3: trả về "path:line: text", báo rõ khi không có kết quả,
        //         và báo khi số kết quả vượt max_results
        throw new NotImplementedException();
    }

    // TODO 4: chặn path traversal. Trả về full path nếu nằm trong Root,
    //         ngược lại ném lỗi có thông báo actionable.
    static string ResolveSafe(string relativePath) => throw new NotImplementedException();
}
