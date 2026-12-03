using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Npgsql;

namespace PianoApp.Api.Data;

public class PianoAppDbContextFactory : IDesignTimeDbContextFactory<PianoAppDbContext>
{
    public PianoAppDbContext CreateDbContext(string[] args)
    {
        var envFile = FindRootEnvFile();
        var envFileValues = envFile is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : ReadEnvFile(envFile);

        var database = GetSetting("POSTGRES_DB", envFileValues);
        var username = GetSetting("POSTGRES_USER", envFileValues);
        var password = GetSetting("POSTGRES_PASSWORD", envFileValues);
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(database)) missing.Add("POSTGRES_DB");
        if (string.IsNullOrWhiteSpace(username)) missing.Add("POSTGRES_USER");
        if (string.IsNullOrWhiteSpace(password)) missing.Add("POSTGRES_PASSWORD");
        if (missing.Count > 0)
        {
            throw new InvalidOperationException(
                $"Cannot configure the design-time database connection. Set {string.Join(", ", missing)} " +
                $"in the process environment or in the repository root .env file{(envFile is null ? " (no root .env file was found)" : string.Empty)}.");
        }

        var connectionString = new NpgsqlConnectionStringBuilder
        {
            Host = "localhost",
            Port = 5433,
            Database = database,
            Username = username,
            Password = password
        }.ConnectionString;

        var options = new DbContextOptionsBuilder<PianoAppDbContext>()
            .UseNpgsql(connectionString)
            .Options;
        return new PianoAppDbContext(options);
    }

    private static string? GetSetting(string name, IReadOnlyDictionary<string, string> envFileValues)
        => Environment.GetEnvironmentVariable(name) is { Length: > 0 } environmentValue
            ? environmentValue
            : envFileValues.GetValueOrDefault(name);

    private static string? FindRootEnvFile()
    {
        foreach (var startingDirectory in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var directory = new DirectoryInfo(startingDirectory);
            while (directory is not null)
            {
                var candidate = Path.Combine(directory.FullName, ".env");
                if (File.Exists(candidate)) return candidate;
                directory = directory.Parent;
            }
        }

        return null;
    }

    private static Dictionary<string, string> ReadEnvFile(string path)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rawLine in File.ReadLines(path))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;

            var separator = line.IndexOf('=');
            if (separator <= 0) continue;

            var name = line[..separator].Trim();
            var value = line[(separator + 1)..].Trim();
            if (value.Length >= 2 && ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
                value = value[1..^1];

            values[name] = value;
        }

        return values;
    }
}
