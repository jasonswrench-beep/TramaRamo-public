using System.Security.Cryptography;
using System.Xml;

namespace TramaRamo.Core;

public static partial class StoryScorm12Packaging
{
    /// <summary>
    /// Renders deterministic SCORM 1.2 manifest bytes only for an exact
    /// current verified resume-runtime SCO plan. It writes, packages and
    /// executes nothing.
    /// </summary>
    public static StoryScorm12Manifest RenderResumeManifest(StoryScorm12PackagePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!TryGetResumePackagePlanVerification(plan, out var attested) || attested == null)
            throw new InvalidOperationException("Create a new resume package plan from a current verified resume-output folder.");
        var current = VerifyResumeOutput(plan.SourceDirectory);
        if (!EqualResumeVerification(current, attested)
            || plan.SourceDirectory != current.Directory || plan.SourceTitle != current.Title
            || plan.CourseIdentifier != current.CourseIdentifier || plan.CourseTitle != current.Title
            || plan.ManifestIdentifier != "MANIFEST-" + current.CourseIdentifier
            || plan.OrganizationIdentifier != "ORG-" + current.CourseIdentifier
            || plan.ItemIdentifier != "ITEM-" + current.CourseIdentifier
            || plan.ResourceIdentifier != "RESOURCE-" + current.CourseIdentifier
            || plan.LaunchHref != current.LaunchHref || plan.Schema != "ADL SCORM" || plan.SchemaVersion != "1.2"
            || plan.ResourceType != "webcontent" || plan.ScormType != "sco"
            || plan.Runtime is not { HasLmsApiAdapter: true, ReportsCompletion: true, ReportsScore: false, PersistsResumeState: true }
            || !plan.Files.SequenceEqual(current.Files.Select(file =>
                new StoryScorm12PackageFile(file.RelativePath, file.Size, file.Sha256))))
            throw new InvalidOperationException("The resume package plan or verified runtime folder changed before manifest rendering.");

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
            writer.WriteAttributeString("adlcp", "scormtype", AdlContentPackageNamespace, "sco");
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
        return new StoryScorm12Manifest(ManifestUtf8.GetString(bytes), bytes.LongLength,
            Convert.ToHexString(SHA256.HashData(bytes)));
    }

    private static bool EqualResumeVerification(StoryScorm12ResumeOutputVerification left,
        StoryScorm12ResumeOutputVerification right) =>
        left.Directory == right.Directory && left.CourseIdentifier == right.CourseIdentifier
        && left.Title == right.Title && left.LaunchHref == right.LaunchHref
        && left.CompletionPolicy == right.CompletionPolicy && left.ResumePolicy == right.ResumePolicy
        && left.Runtime == right.Runtime && left.Files.SequenceEqual(right.Files);
}
