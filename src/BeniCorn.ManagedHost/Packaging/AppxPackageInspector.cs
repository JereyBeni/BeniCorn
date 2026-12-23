using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace BeniCorn.ManagedHost.Packaging;

public sealed record AppxPackageInfo(string FilePath, string PackageKind, string? Name, string? Publisher,
    string? Version, string? Architecture, IReadOnlyList<string> BundlePackages,
    IReadOnlyList<string> DllFiles, IReadOnlyList<string> UnityPlayerLibraries);

public static class AppxPackageInspector
{
    public static AppxPackageInfo Inspect(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        using var archive = ZipFile.OpenRead(fullPath);
        var isBundle = fullPath.EndsWith(".appxbundle", StringComparison.OrdinalIgnoreCase)
            || fullPath.EndsWith(".msixbundle", StringComparison.OrdinalIgnoreCase);
        var manifestName = isBundle ? "AppxMetadata/AppxBundleManifest.xml" : "AppxManifest.xml";
        var manifestEntry = archive.GetEntry(manifestName)
            ?? throw new InvalidDataException($"Package manifest not found: {manifestName}.");
        var document = LoadXml(manifestEntry);
        var identity = document.Descendants().FirstOrDefault(x => x.Name.LocalName == "Identity");
        var bundlePackages = document.Descendants().Where(x => x.Name.LocalName == "Package")
            .Select(x => (string?)x.Attribute("FileName")).Where(x => !string.IsNullOrWhiteSpace(x)).Cast<string>().ToArray();
        var dllFiles = archive.Entries.Where(x => x.FullName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            .Select(x => x.FullName).ToArray();
        var unityPlayer = dllFiles.Where(x => x.EndsWith("UnityPlayer.dll", StringComparison.OrdinalIgnoreCase)).ToArray();

        return new AppxPackageInfo(fullPath, isBundle ? "AppX bundle" : "AppX package",
            (string?)identity?.Attribute("Name"), (string?)identity?.Attribute("Publisher"),
            (string?)identity?.Attribute("Version"), (string?)identity?.Attribute("ProcessorArchitecture"),
            bundlePackages, dllFiles, unityPlayer);
    }

    private static XDocument LoadXml(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true
        });
        return XDocument.Load(reader);
    }
}
