using System.Xml.Linq;

namespace TramaRamo.Core;

public enum StoryAssessmentFamily { Unresolved }
public enum StoryAssessmentForm { MultipleChoice }

public sealed record StoryAssessmentAnswerInventory(
    string ObjectId,
    string ObjectName,
    string Label,
    int Order,
    bool IsInitiallySelected)
{
    public override string ToString() => Label;
}

public sealed record StoryAssessmentQuestionInventory(
    string SlidePartName,
    string SlideId,
    string SlideName,
    string SceneName,
    string InteractionId,
    string InteractionName,
    string SourceKind,
    StoryAssessmentForm Form,
    StoryAssessmentFamily Family,
    IReadOnlyList<StoryAssessmentAnswerInventory> Answers);

public sealed record StoryAssessmentQuestionBankSlideInventory(
    string SlidePartName,
    string SlideId,
    string SlideName,
    int Order,
    IReadOnlyList<StoryAssessmentQuestionInventory> MappedQuestions);

public sealed record StoryAssessmentQuestionBankInventory(
    string BankId,
    string BankName,
    IReadOnlyList<StoryAssessmentQuestionBankSlideInventory> Slides);

public sealed record StoryAssessmentResultsPresenceInventory(
    string SlidePartName,
    string SlideId,
    string SlideName,
    string SceneName,
    string InteractionId,
    string InteractionName,
    string SourceKind,
    int SourceOrder);

public sealed partial class StoryProject
{
    /// <summary>
    /// Returns only closed direct base-slide multiChoiceIntr containers with
    /// two through ten ordered radio references. Family, correctness, points,
    /// attempts, feedback, branching and scoring deliberately stay unresolved.
    /// This is a read-only projection and changes no package/history state.
    /// </summary>
    public IReadOnlyList<StoryAssessmentQuestionInventory> GetAssessmentQuestionInventory()
    {
        var result = new List<StoryAssessmentQuestionInventory>();
        foreach (var slide in Slides)
        {
            try
            {
                var root = GetPart(slide.PartName).Current(_edits).Root;
                if (root == null || root.Name.LocalName != "sld"
                    || !A(root, "g").Equals(slide.Id, StringComparison.OrdinalIgnoreCase)) continue;
                var shapeLists = root.Elements().Where(element => element.Name.LocalName == "shapeLst").ToArray();
                if (shapeLists.Length != 1 || shapeLists[0].Name.Namespace != root.Name.Namespace) continue;
                var sources = shapeLists[0].Elements().Where(element => element.Name.LocalName != "g").ToArray();
                var sourceIds = sources.Select(element => A(element, "g")).Where(id => id.Length > 0).ToArray();

                foreach (var interaction in sources.Where(element => element.Name.LocalName == "multiChoiceIntr"))
                {
                    var interactionId = A(interaction, "g");
                    if (!Guid.TryParseExact(interactionId, "D", out var parsedInteraction) || parsedInteraction == Guid.Empty
                        || interaction.Name.Namespace != root.Name.Namespace || A(interaction, "parentG").Length > 0
                        || sourceIds.Count(id => id.Equals(interactionId, StringComparison.OrdinalIgnoreCase)) != 1) continue;
                    var interactionModels = slide.Objects.Where(item => item.LayerId.Length == 0 && !item.IsInherited
                        && item.PartName == slide.PartName && item.Id.Equals(interactionId, StringComparison.OrdinalIgnoreCase)
                        && item.Kind == "multiChoiceIntr" && item.IsVisualContainer).ToArray();
                    if (interactionModels.Length != 1) continue;

                    var childLists = interaction.Elements().Where(element => element.Name.LocalName == "childLst").ToArray();
                    if (childLists.Length != 1 || childLists[0].Name.Namespace != root.Name.Namespace
                        || childLists[0].Attributes().Any(attribute => !attribute.IsNamespaceDeclaration)
                        || childLists[0].Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value))) continue;
                    var references = childLists[0].Elements().ToArray();
                    if (references.Length is < 2 or > 10 || references.Any(reference => reference.Name.LocalName != "g"
                            || reference.Name.Namespace != root.Name.Namespace || reference.HasAttributes || reference.HasElements
                            || !Guid.TryParseExact(reference.Value.Trim(), "D", out var id) || id == Guid.Empty)) continue;
                    var answerIds = references.Select(reference => reference.Value.Trim()).ToArray();
                    if (answerIds.Distinct(StringComparer.OrdinalIgnoreCase).Count() != answerIds.Length) continue;

                    var answers = new List<StoryAssessmentAnswerInventory>();
                    var closed = true;
                    for (var order = 0; order < answerIds.Length; order++)
                    {
                        var answerId = answerIds[order];
                        var answerSources = sources.Where(element => A(element, "g").Equals(answerId, StringComparison.OrdinalIgnoreCase)).ToArray();
                        var answerModels = slide.Objects.Where(item => item.LayerId.Length == 0 && !item.IsInherited
                            && item.PartName == slide.PartName && item.Id.Equals(answerId, StringComparison.OrdinalIgnoreCase)
                            && item.Kind == "radio" && !item.IsVisualContainer).ToArray();
                        if (answerSources.Length != 1 || answerSources[0].Name.LocalName != "radio"
                            || answerSources[0].Name.Namespace != root.Name.Namespace || A(answerSources[0], "parentG").Length > 0
                            || answerModels.Length != 1 || string.IsNullOrWhiteSpace(answerModels[0].Text)
                            || answerModels[0].Text.Length > 100000 || A(answerSources[0], "initState") is not ("" or "Normal" or "Selected"))
                        { closed = false; break; }
                        answers.Add(new StoryAssessmentAnswerInventory(answerId, answerModels[0].Name,
                            answerModels[0].Text, order, A(answerSources[0], "initState") == "Selected"));
                    }
                    if (!closed || answers.Count(answer => answer.IsInitiallySelected) > 1) continue;
                    result.Add(new StoryAssessmentQuestionInventory(slide.PartName, slide.Id, slide.Name, slide.SceneName,
                        interactionId, interactionModels[0].Name, interaction.Name.LocalName,
                        StoryAssessmentForm.MultipleChoice, StoryAssessmentFamily.Unresolved, answers.AsReadOnly()));
                }
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException)
            {
                // Unclosed assessment source remains preserved and inspectable through ordinary slide/object models.
            }
        }
        return result.AsReadOnly();
    }

    /// <summary>
    /// Projects only already-mapped source question-bank scene membership and
    /// its stored slide order. Closed question candidates are attached by exact
    /// slide identity; an empty list means no closed question was mapped and is
    /// not a claim that the bank slide has no assessment behavior.
    /// </summary>
    public IReadOnlyList<StoryAssessmentQuestionBankInventory> GetAssessmentQuestionBankInventory()
    {
        var result = new List<StoryAssessmentQuestionBankInventory>();
        var questions = GetAssessmentQuestionInventory().GroupBy(question => question.SlidePartName, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<StoryAssessmentQuestionInventory>)group.ToArray(), StringComparer.Ordinal);
        var banks = Scenes.Where(scene => scene.IsQuestionBank).ToArray();
        if (banks.Length > 1024) return result.AsReadOnly();
        var bankIds = banks.Select(bank => bank.Id).ToArray();
        var ownedParts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var bank in banks)
        {
            if (bank.ProjectIdentity != _identity || !Guid.TryParseExact(bank.Id, "D", out var bankId) || bankId == Guid.Empty
                || string.IsNullOrWhiteSpace(bank.Name) || bank.Slides.Count > 10000
                || bankIds.Count(id => id.Equals(bank.Id, StringComparison.OrdinalIgnoreCase)) != 1) continue;
            var members = new List<StoryAssessmentQuestionBankSlideInventory>();
            var localParts = new HashSet<string>(StringComparer.Ordinal);
            var closed = true;
            for (var order = 0; order < bank.Slides.Count; order++)
            {
                var slide = bank.Slides[order];
                if (slide.ProjectIdentity != _identity || string.IsNullOrWhiteSpace(slide.PartName)
                    || !Guid.TryParseExact(slide.Id, "D", out var slideId) || slideId == Guid.Empty
                    || !localParts.Add(slide.PartName) || ownedParts.Contains(slide.PartName)
                    || Slides.Count(item => item.PartName == slide.PartName
                        && item.Id.Equals(slide.Id, StringComparison.OrdinalIgnoreCase)) != 1)
                { closed = false; break; }
                var mapped = questions.GetValueOrDefault(slide.PartName) ?? [];
                if (mapped.Any(question => !question.SlideId.Equals(slide.Id, StringComparison.OrdinalIgnoreCase)))
                { closed = false; break; }
                members.Add(new StoryAssessmentQuestionBankSlideInventory(slide.PartName, slide.Id, slide.Name,
                    order, mapped.ToArray()));
            }
            if (!closed) continue;
            foreach (var part in localParts) ownedParts.Add(part);
            result.Add(new StoryAssessmentQuestionBankInventory(bank.Id, bank.Name, members.AsReadOnly()));
        }
        return result.AsReadOnly();
    }

    /// <summary>
    /// Presence-only inventory of unique direct base-slide rsltsIntr owners.
    /// Results type, included questions, score/pass behavior, submission and
    /// LMS tracking remain deliberately unresolved.
    /// </summary>
    public IReadOnlyList<StoryAssessmentResultsPresenceInventory> GetAssessmentResultsPresenceInventory()
    {
        var result = new List<StoryAssessmentResultsPresenceInventory>();
        foreach (var slide in Slides)
        {
            try
            {
                var root = GetPart(slide.PartName).Current(_edits).Root;
                if (root == null || root.Name.LocalName != "sld"
                    || !A(root, "g").Equals(slide.Id, StringComparison.OrdinalIgnoreCase)) continue;
                var shapeLists = root.Elements().Where(element => element.Name.LocalName == "shapeLst").ToArray();
                if (shapeLists.Length != 1 || shapeLists[0].Name.Namespace != root.Name.Namespace) continue;
                var sources = shapeLists[0].Elements().Where(element => element.Name.LocalName != "g").ToArray();
                var sourceIds = sources.Select(element => A(element, "g")).Where(id => id.Length > 0).ToArray();
                if (sources.Count(element => element.Name.LocalName == "rsltsIntr") > 32) continue;
                foreach (var item in sources.Select((element, order) => (element, order))
                             .Where(item => item.element.Name.LocalName == "rsltsIntr"))
                {
                    var id = A(item.element, "g");
                    if (!Guid.TryParseExact(id, "D", out var interactionId) || interactionId == Guid.Empty
                        || item.element.Name.Namespace != root.Name.Namespace || A(item.element, "parentG").Length > 0
                        || sourceIds.Count(sourceId => sourceId.Equals(id, StringComparison.OrdinalIgnoreCase)) != 1) continue;
                    var models = slide.Objects.Where(model => model.ProjectIdentity == _identity
                        && model.LayerId.Length == 0 && !model.IsInherited && model.PartName == slide.PartName
                        && model.Id.Equals(id, StringComparison.OrdinalIgnoreCase) && model.Kind == "rsltsIntr").ToArray();
                    if (models.Length != 1) continue;
                    result.Add(new StoryAssessmentResultsPresenceInventory(slide.PartName, slide.Id, slide.Name,
                        slide.SceneName, id, models[0].Name, item.element.Name.LocalName, item.order));
                    if (result.Count > 4096) return Array.Empty<StoryAssessmentResultsPresenceInventory>();
                }
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException)
            {
                // Unsupported results source remains preserved through ordinary slide/object inspection.
            }
        }
        return result.GroupBy(item => item.InteractionId, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() == 1).Select(group => group.Single()).ToList().AsReadOnly();
    }
}
