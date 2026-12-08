using System.Security.Cryptography;
using System.Text;
using System.Xml;

namespace TramaRamo.Core;

public sealed record StoryScorm12Manifest(string Xml, long Utf8Size, string Sha256)
{
    public byte[] GetUtf8Bytes() => new UTF8Encoding(false, true).GetBytes(Xml);
}

public static partial class StoryScorm12Packaging
{
    private const string ContentPackageNamespace = "http://www.imsproject.org/xsd/imscp_rootv1p1p2";
    private const string AdlContentPackageNamespace = "http://www.adlnet.org/xsd/adlcp_rootv1p2";
    private const string XmlSchemaInstanceNamespace = "http://www.w3.org/2001/XMLSchema-instance";
    private const string SchemaLocation =
        "http://www.imsproject.org/xsd/imscp_rootv1p1p2 imscp_rootv1p1p2.xsd " +
        "http://www.adlnet.org/xsd/adlcp_rootv1p2 adlcp_rootv1p2.xsd";
    private static readonly UTF8Encoding ManifestUtf8 = new(false, true);

    /// <summary>
    /// Renders strict detached bytes only. The current no-runtime content is
    /// correctly declared as an asset, not as a communicating SCO.
    /// </summary>
    public static StoryScorm12Manifest RenderManifest(StoryScorm12PackagePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!PackagePlans.TryGetValue(plan, out var attestation))
            throw new InvalidOperationException("Create a new SCORM package plan from the current verified folder.");
        var current = StoryHtmlExportVerifier.Verify(plan.SourceDirectory);
        if (!EqualVerification(current, attestation.Verification)
            || plan.SourceDirectory != current.Directory || plan.SourceTitle != current.Title
            || plan.LaunchHref != "index.html" || plan.Schema != "ADL SCORM" || plan.SchemaVersion != "1.2"
            || plan.ResourceType != "webcontent" || plan.ScormType != "asset"
            || plan.Runtime is not { HasLmsApiAdapter: false, ReportsCompletion: false, ReportsScore: false, PersistsResumeState: false }
            || !plan.Files.SequenceEqual(current.Files.Select(file => new StoryScorm12PackageFile(file.RelativePath, file.Size, file.Sha256))))
            throw new InvalidOperationException("The SCORM package plan or verified folder changed before manifest rendering.");

        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, new XmlWriterSettings
        {
            Encoding = ManifestUtf8,
            Indent = true,
            IndentChars = "  ",
            NewLineChars = "\n",
            NewLineHandling = NewLineHandling.None,
            OmitXmlDeclaration = false,
            CloseOutput = false
        }))
        {
            writer.WriteStartDocument();
            writer.WriteStartElement("manifest", ContentPackageNamespace);
            writer.WriteAttributeString("identifier", plan.ManifestIdentifier);
            writer.WriteAttributeString("version", "1.0");
            writer.WriteAttributeString("xmlns", "adlcp", null, AdlContentPackageNamespace);
            writer.WriteAttributeString("xmlns", "xsi", null, XmlSchemaInstanceNamespace);
            writer.WriteAttributeString("xsi", "schemaLocation", XmlSchemaInstanceNamespace, SchemaLocation);

            writer.WriteStartElement("metadata", ContentPackageNamespace);
            writer.WriteElementString("schema", ContentPackageNamespace, plan.Schema);
            writer.WriteElementString("schemaversion", ContentPackageNamespace, plan.SchemaVersion);
            writer.WriteEndElement();

            writer.WriteStartElement("organizations", ContentPackageNamespace);
            writer.WriteAttributeString("default", plan.OrganizationIdentifier);
            writer.WriteStartElement("organization", ContentPackageNamespace);
            writer.WriteAttributeString("identifier", plan.OrganizationIdentifier);
            writer.WriteElementString("title", ContentPackageNamespace, plan.CourseTitle);
            writer.WriteStartElement("item", ContentPackageNamespace);
            writer.WriteAttributeString("identifier", plan.ItemIdentifier);
            writer.WriteAttributeString("identifierref", plan.ResourceIdentifier);
            writer.WriteAttributeString("isvisible", "true");
            writer.WriteElementString("title", ContentPackageNamespace, plan.CourseTitle);
            writer.WriteEndElement();
            writer.WriteEndElement();
            writer.WriteEndElement();

            writer.WriteStartElement("resources", ContentPackageNamespace);
            writer.WriteStartElement("resource", ContentPackageNamespace);
            writer.WriteAttributeString("identifier", plan.ResourceIdentifier);
            writer.WriteAttributeString("type", plan.ResourceType);
            writer.WriteAttributeString("adlcp", "scormtype", AdlContentPackageNamespace, plan.ScormType);
            writer.WriteAttributeString("href", plan.LaunchHref);
            foreach (var file in plan.Files)
            {
                writer.WriteStartElement("file", ContentPackageNamespace);
                writer.WriteAttributeString("href", file.RelativePath);
                writer.WriteEndElement();
            }
            writer.WriteEndElement();
            writer.WriteEndElement();
            writer.WriteEndElement();
            writer.WriteEndDocument();
        }
        var bytes = stream.ToArray();
        var xml = ManifestUtf8.GetString(bytes);
        return new StoryScorm12Manifest(xml, bytes.LongLength, Convert.ToHexString(SHA256.HashData(bytes)));
    }

    private static bool EqualVerification(StoryHtmlExportVerification left, StoryHtmlExportVerification right) =>
        left.Directory == right.Directory && left.Title == right.Title
        && left.CanvasWidth == right.CanvasWidth && left.CanvasHeight == right.CanvasHeight
        && left.SlideCount == right.SlideCount && left.ObjectCount == right.ObjectCount
        && left.Files.SequenceEqual(right.Files);
}
