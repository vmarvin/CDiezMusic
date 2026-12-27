using PriFormat;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace PriDump;

class Program
{
    static void Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length < 2)
        {
            Console.WriteLine("Usage: PriDump <pri> <outdir> [split]");
            return;
        }
        string priPath = args[0];
        string outDir = args[1];
        bool split = args.Length > 2 && args[2] == "split";
        Directory.CreateDirectory(outDir);
        var tsv = new List<string> { "name\ttype\tlength\tqualifiers\tfile" };
        var strs = new List<string> { "name\tlang\tvalue" };
        using var stream = File.OpenRead(priPath);
        PriFile priFile = PriFile.Parse(stream);
        int embedded = 0, saved = 0, total = 0;
        var seen = new HashSet<string>();

        foreach (var resourceMapSectionRef in priFile.PriDescriptorSection.ResourceMapSections)
        {
            ResourceMapSection resourceMapSection = priFile.GetSectionByRef(resourceMapSectionRef);
            if (resourceMapSection.HierarchicalSchemaReference != null)
                continue;
            DecisionInfoSection decisionInfoSection = priFile.GetSectionByRef(resourceMapSection.DecisionInfoSection);
            foreach (var candidateSet in resourceMapSection.CandidateSets.Values)
            {
                ResourceMapItem item = priFile.GetResourceMapItemByRef(candidateSet.ResourceMapItem);
                total++;
                foreach (var candidate in candidateSet.Candidates)
                {
                    if (candidate.SourceFile != null)
                    {
                        tsv.Add($"{item.FullName}\tExternalFile\t0\t\t{priFile.GetReferencedFileByRef(candidate.SourceFile.Value).FullName}");
                        continue;
                    }
                    ByteSpan byteSpan;
                    if (candidate.DataItem != null)
                        byteSpan = priFile.GetDataItemByRef(candidate.DataItem.Value);
                    else
                        byteSpan = candidate.Data!.Value;
                    byte[] data = new byte[byteSpan.Length];
                    stream.Seek(byteSpan.Offset, SeekOrigin.Begin);
                    stream.ReadExactly(data);
                    QualifierSet qualifierSet = decisionInfoSection.QualifierSets[candidate.QualifierSet];
                    string qualifiers = string.Join(",", qualifierSet.Qualifiers.Select(q => $"{q.Type}={q.Value}"));
                    bool isXbf = data.Length >= 4 && data[0] == (byte)'X' && data[1] == (byte)'B' && data[2] == (byte)'F' && data[3] == 0;
                    bool nameXbf = item.FullName.EndsWith(".xbf", StringComparison.OrdinalIgnoreCase) || item.FullName.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase) || item.FullName.EndsWith(".xr.xml", StringComparison.OrdinalIgnoreCase);
                    string extra = "";
                    if (candidate.Type == ResourceValueType.EmbeddedData || isXbf)
                    {
                        embedded++;
                        if (isXbf || nameXbf)
                        {
                            string baseName = item.FullName.Replace('/', '_').Replace('\\', '_');
                            string fileName;
                            if (split && !seen.Add(baseName))
                            {
                                int n = 2;
                                while (!seen.Add(baseName + "_" + n)) n++;
                                baseName += "_" + n;
                            }
                            fileName = baseName + ".xbf";
                            File.WriteAllBytes(Path.Combine(outDir, fileName), data);
                            saved++;
                            extra = fileName;
                        }
                    }
                    if (candidate.Type == ResourceValueType.String || candidate.Type == ResourceValueType.Utf8String || candidate.Type == ResourceValueType.AsciiString)
                    {
                        string sval = candidate.Type == ResourceValueType.String ? Encoding.Unicode.GetString(data).TrimEnd('\0')
                            : candidate.Type == ResourceValueType.Utf8String ? Encoding.UTF8.GetString(data).TrimEnd('\0')
                            : Encoding.ASCII.GetString(data).TrimEnd('\0');
                        string lang = "";
                        foreach (var q in qualifierSet.Qualifiers)
                            if (q.Type.ToString() == "Language") lang = q.Value ?? "";
                        strs.Add($"{item.FullName}\t{lang}\t{sval.Replace("\t", "\\t").Replace("\n", "\\n").Replace("\r", "\\r")}");
                    }
                    string val = candidate.Type == ResourceValueType.EmbeddedData ? $"<embedded {data.Length}>"
                        : (data.Length > 160 ? $"<{data.Length} bytes>" : "");
                    tsv.Add($"{item.FullName}\t{candidate.Type}\t{data.Length}\t{qualifiers}\t{extra}");
                    Console.WriteLine($"{item.FullName}\t{candidate.Type}\t{data.Length}\t{qualifiers}\t{extra}\tfirst={BitConverter.ToString(data.Take(8).ToArray())}");
                }
            }
        }
        tsv.Add($"# totalItems={total} embedded={embedded} saved={saved}");
        File.WriteAllLines(Path.Combine(outDir, "_items.tsv"), tsv, Encoding.UTF8);
        File.WriteAllLines(Path.Combine(outDir, "_strings.tsv"), strs, Encoding.UTF8);
        Console.WriteLine($"TOTAL items={total} embedded={embedded} saved={saved}");
    }
}
