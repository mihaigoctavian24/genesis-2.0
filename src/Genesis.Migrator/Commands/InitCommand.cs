using System.Text.Json;
using Genesis.Migrator.Init;

namespace Genesis.Migrator.Commands;

internal static class InitCommand
{
    public static async Task<int> RunAsync(string connectionString, string file, TextWriter output, CancellationToken ct)
    {
        string json;
        try
        {
            json = await File.ReadAllTextAsync(file, ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            output.WriteLine($"init: cannot read the file ({ex.GetType().Name}).");
            return 2;
        }

        InitConfig config;
        try
        {
            config = InitConfig.Parse(json).Normalized();
        }
        catch (JsonException ex)
        {
            // The message names the property path, never the value.
            output.WriteLine($"init: the file is not valid: {ex.Message}");
            return 2;
        }

        var errors = InitValidator.Validate(config);
        if (errors.Count > 0)
        {
            output.WriteLine("init: the file is not valid:");
            foreach (var error in errors)
            {
                output.WriteLine($"  - {error}");
            }

            return 2;
        }

        return await InitRunner.RunAsync(connectionString, config, output, ct);
    }
}
