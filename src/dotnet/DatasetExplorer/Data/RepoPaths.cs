namespace DatasetExplorer.Data;

/// <summary>Finds the repository root: the nearest folder above the app that holds AGENTS.md and data/.</summary>
public static class RepoPaths
{
    public static readonly string Root = Find();

    private static string Find()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AGENTS.md")) && Directory.Exists(Path.Combine(dir.FullName, "data")))
                return dir.FullName;
        }
        throw new DirectoryNotFoundException($"No repository root (AGENTS.md + data/) above {AppContext.BaseDirectory}");
    }
}
