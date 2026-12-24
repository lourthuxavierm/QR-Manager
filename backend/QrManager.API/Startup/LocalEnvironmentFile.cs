namespace QrManager.API.Startup;

/// <summary>
/// Loads <c>env.development</c> (if present) into environment variables before the host is built.
/// Variables already set in the environment win.
/// </summary>
public static class LocalEnvironmentFile
{
    public static void Load()
    {
        var candidates = new[]
        {
            Path.Combine(Directory.GetCurrentDirectory(), "env.development"),
            Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "env.development")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "env.development"))
        };

        var envFilePath = candidates.FirstOrDefault(File.Exists);
        if (envFilePath is null)
        {
            return;
        }

        foreach (var rawLine in File.ReadLines(envFilePath))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
            {
                continue;
            }

            var separatorIndex = line.IndexOf('=');
            if (separatorIndex <= 0)
            {
                continue;
            }

            var key = line[..separatorIndex].Trim();
            var value = line[(separatorIndex + 1)..].Trim();

            if (string.IsNullOrWhiteSpace(key) || Environment.GetEnvironmentVariable(key) is not null)
            {
                continue;
            }

            Environment.SetEnvironmentVariable(key, value);
        }
    }
}
