using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using ModelContextProtocol.Server;

namespace JediEdit.Services;

internal static class McpHost
{
    internal static async Task<int> Run(string[] args)
    {
        try
        {
            var profiles = ProfileStore.Load(out string? problem);
            if (problem != null) throw new InvalidDataException(problem);
            if (args is ["--mcp", "--list-profiles"])
            {
                Console.WriteLine(JsonSerializer.Serialize(profiles.Select(p => new { p.Id, p.Name, Game = p.Kind.ToString() })));
                return 0;
            }
            if (args is not ["--mcp", var profile, var output] || !Path.IsPathFullyQualified(output))
                throw new ArgumentException("Usage: --mcp <profile name or ID> <absolute export directory>");
            var matches = profiles.Where(p => p.Name.Equals(profile, StringComparison.OrdinalIgnoreCase)
                || p.Id.ToString().Equals(profile, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length != 1)
                throw new ArgumentException("Choose one unique profile using --mcp --list-profiles.");

            string root = Path.Combine(AppContext.BaseDirectory, "Templates");
            var templates = LoadTemplates(root, matches[0].Kind);
            var options = Options(new McpTools(matches[0], templates, output, SettingsStore.Load(out _).FileLimits));
            await using var server = McpServer.Create(new StdioServerTransport(options), options);
            await server.RunAsync();
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    internal static TemplateService LoadTemplates(string root, GameKind game)
    {
        var enums = new EnumDataService(Path.Combine(root, "enums"));
        var templates = new TemplateService(Path.Combine(root, "formats"), enums);
        if (templates.LoadProblems.Count != 0)
            throw new InvalidDataException("Check Templates installation. " + string.Join(", ", templates.LoadProblems));
        if (!enums.ForGame(game).HasValues)
            throw new InvalidDataException($"No enum values loaded for {game}. Check Templates/enums.");
        if (templates.Templates.Count == 0)
            throw new InvalidDataException("No templates loaded. Check Templates/formats.");
        return templates;
    }

    internal static McpServerOptions Options(McpTools tools) => new()
    {
        ServerInfo = new() { Name = "JediEdit", Version = typeof(McpHost).Assembly.GetName().Version!.ToString() },
        ToolCollection = new()
        {
            McpServerTool.Create(tools.Search),
            McpServerTool.Create(tools.Statistics),
            McpServerTool.Create(tools.FindReferences),
            McpServerTool.Create(tools.PreviewEdits),
            McpServerTool.Create(tools.Preview),
            McpServerTool.Create(tools.InspectModel),
            McpServerTool.Create(tools.ModelReport),
            McpServerTool.Create(tools.Describe),
            McpServerTool.Create(tools.Validate),
            McpServerTool.Create(tools.Save)
        }
    };
}
