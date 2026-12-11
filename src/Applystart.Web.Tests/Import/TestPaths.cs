namespace Applystart.Web.Tests.Import;

public static class TestPaths
{
    public static string LegacyDir
    {
        get
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "data", "legacy"))) d = d.Parent;
            return Path.Combine(d?.FullName ?? throw new DirectoryNotFoundException("data/legacy not found"), "data", "legacy");
        }
    }
    public static string Workbook => Path.Combine(LegacyDir, "Applystart_Synthetic_Legacy_Export.xlsx");
    public static string FilesDir => Path.Combine(LegacyDir, "files");
}
