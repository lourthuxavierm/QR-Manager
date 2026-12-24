namespace QrManager.Infrastructure.Data.Migrations;

/// <summary>Reads a script embedded from <c>backend/database/schema</c>.</summary>
public static class SchemaScript
{
    public static string Read(string fileName)
    {
        using var stream = typeof(SchemaScript).Assembly.GetManifestResourceStream($"QrManager.Schema.{fileName}")
            ?? throw new InvalidOperationException($"Schema script {fileName} is not embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
