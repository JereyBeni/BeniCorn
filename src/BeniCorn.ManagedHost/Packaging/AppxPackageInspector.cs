using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace BeniCorn.ManagedHost.Packaging;

public sealed record AppxPackageInfo(string FilePath, string PackageKind, string? Name, string? Publisher,
    string? Version, string? Architecture, IReadOnlyList<string> BundlePackages,
    IReadOnlyList<string> DllFiles, IReadOnlyList<string> UnityPlayerLibraries,
    IReadOnlyList<string> Capabilities, IReadOnlyList<string> Dependencies, IReadOnlyList<string> Applications);

public static class AppxPackageInspector
{
    private const long MaximumNestedPackageSize = 512L * 1024 * 1024;

    public static AppxPackageInfo Inspect(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        using var archive = ZipFile.OpenRead(fullPath);
        return Inspect(archive, fullPath);
    }

    /// <summary>Inspects the ARM application package inside a bundle, or returns null if there is none.</summary>
    public static AppxPackageInfo? InspectArmPackage(string bundlePath)
    {
        using var bundle = ZipFile.OpenRead(Path.GetFullPath(bundlePath));
        var manifest = bundle.GetEntry("AppxMetadata/AppxBundleManifest.xml")
            ?? throw new InvalidDataException("Bundle manifest not found.");
        var fileName = LoadXml(manifest).Descendants()
            .Where(x => x.Name.LocalName == "Package"
                && string.Equals((string?)x.Attribute("Architecture"), "arm", StringComparison.OrdinalIgnoreCase))
            .Select(x => (string?)x.Attribute("FileName")).FirstOrDefault();
        if (fileName is null) return null;
        var entry = bundle.GetEntry(fileName) ?? throw new InvalidDataException($"Bundle is missing {fileName}.");
        if (entry.Length > MaximumNestedPackageSize) throw new InvalidDataException($"{fileName} is too large to inspect.");

        using var buffer = new MemoryStream();
        using (var source = entry.Open()) source.CopyTo(buffer);
        buffer.Position = 0;
        using var nested = new ZipArchive(buffer, ZipArchiveMode.Read);
        return Inspect(nested, fileName);
    }

    private static AppxPackageInfo Inspect(ZipArchive archive, string fullPath)
    {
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
        var capabilities = document.Descendants()
            .Where(x => x.Name.LocalName is "Capability" or "DeviceCapability")
            .Select(x => (string?)x.Attribute("Name")).Where(x => !string.IsNullOrWhiteSpace(x)).Cast<string>().Distinct().ToArray();
        var dependencies = document.Descendants().Where(x => x.Name.LocalName == "PackageDependency")
            .Select(x => (string?)x.Attribute("Name")).Where(x => !string.IsNullOrWhiteSpace(x)).Cast<string>().Distinct().ToArray();
        var applications = document.Descendants().Where(x => x.Name.LocalName == "Application")
            .Select(x => (string?)x.Attribute("Id")).Where(x => !string.IsNullOrWhiteSpace(x)).Cast<string>().ToArray();

        return new AppxPackageInfo(fullPath, isBundle ? "AppX bundle" : "AppX package",
            (string?)identity?.Attribute("Name"), (string?)identity?.Attribute("Publisher"),
            (string?)identity?.Attribute("Version"), (string?)identity?.Attribute("ProcessorArchitecture"),
            bundlePackages, dllFiles, unityPlayer, capabilities, dependencies, applications);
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
