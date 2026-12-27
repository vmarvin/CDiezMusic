using System.Globalization;
using System.Text;
using XbfTools.XbfFormat;

namespace BatchXbf2Xaml;

internal class Program
{
    public static int Main(string[] args)
    {
        var englishCulture = CultureInfo.GetCultureInfo("en-US");
        CultureInfo.CurrentCulture = englishCulture;
        CultureInfo.DefaultThreadCurrentCulture = englishCulture;
        CultureInfo.CurrentUICulture = englishCulture;
        CultureInfo.DefaultThreadCurrentUICulture = englishCulture;
        Console.OutputEncoding = Encoding.UTF8;

        if (args.Length < 2)
        {
            Console.WriteLine("Usage: BatchXbf2Xaml <inputDir> <outputDir>");
            return 2;
        }
        string inDir = args[0];
        string outDir = args[1];
        Directory.CreateDirectory(outDir);
        int ok = 0, fail = 0;
        foreach (var file in Directory.GetFiles(inDir, "*.xbf").OrderBy(f => f))
        {
            string name = Path.GetFileNameWithoutExtension(file);
            string outFile = Path.Combine(outDir, name + ".xaml");
            try
            {
                using var reader = new XbfReader(file);
                if (reader.Header.MajorFileVersion != 2)
                {
                    Console.WriteLine($"SKIP {name}: version {reader.Header.MajorFileVersion}.{reader.Header.MinorFileVersion}");
                    fail++;
                    continue;
                }
                var rootObject = reader.ReadRootNodeSection();
                string xaml = rootObject.ToString();
                File.WriteAllText(outFile, xaml, Encoding.UTF8);
                ok++;
                Console.WriteLine($"OK {name} ({xaml.Length} chars)");
            }
            catch (Exception ex)
            {
                fail++;
                Console.WriteLine($"FAIL {name}: {ex.GetType().Name}: {ex.Message}");
                File.WriteAllText(Path.Combine(outDir, name + ".error.txt"), ex.ToString(), Encoding.UTF8);
            }
        }
        Console.WriteLine($"DONE ok={ok} fail={fail}");
        return 0;
    }
}
