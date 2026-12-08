using System.Windows;

namespace TramaRamo.App;

public partial class MainWindow
{
    private void RefreshSlideMenuVisibilityControl()
    {
        if (HideFromMenuCheck == null || HideFromMenuHelp == null) return;
        var editable = !_busy && !_storyView && !HasDrafts && _project?.CanEditSlideMenuVisibility(_slide) == true;
        HideFromMenuCheck.IsEnabled = editable;
        HideFromMenuHelp.Text = editable
            ? "This changes only the existing stored menu-visibility flag. Slide count, review, advance and revisit settings stay unchanged."
            : "Available only outside Story View when the selected slide has one mapped direct true/false menu-visibility flag and no editor drafts.";
    }

    private void RestoreSlideMenuVisibilityCheck()
    {
        var loading = _loading; _loading = true;
        HideFromMenuCheck.IsChecked = _slide?.IsHiddenFromMenu == true;
        _loading = loading;
    }

    private void SlideMenuVisibility_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (_busy || _storyView || _project == null || _slide == null)
        {
            RestoreSlideMenuVisibilityCheck(); return;
        }
        var desired = HideFromMenuCheck.IsChecked == true;
        if (!ResolveDrafts()) { RestoreSlideMenuVisibilityCheck(); return; }
        var project = _project; var part = _slide.PartName; var objectId = _object?.Id; var layer = _layerId; var run = _runIndex;
        try
        {
            var current = project.Slides.SingleOrDefault(slide => slide.PartName == part)
                ?? throw new InvalidOperationException("The selected slide is no longer available.");
            if (!project.CanEditSlideMenuVisibility(current))
                throw new NotSupportedException("This slide no longer has one mapped direct menu-visibility flag.");
            project.SetSlideHiddenFromMenu(current, desired);
            RefreshProject(part, objectId, layer, run);
            ErrorBanner.Visibility = Visibility.Collapsed; HideFromMenuCheck.Focus();
            SetStatus(desired
                ? "Stored this slide as hidden from the player menu. Slide count, review, advance and revisit settings were not changed; Undo restores the flag."
                : "Stored this slide as visible in the player menu. Other slide properties were not changed; Undo restores the flag.");
        }
        catch (Exception error)
        {
            RefreshProject(part, objectId, layer, run);
            ShowError("Could not change slide menu visibility", error);
        }
    }

    private void RefreshSlideCountControl()
    {
        if (IncludeInSlideCountCheck == null || IncludeInSlideCountHelp == null) return;
        var editable = !_busy && !_storyView && !HasDrafts && _project?.CanEditSlideCountInclusion(_slide) == true;
        IncludeInSlideCountCheck.IsEnabled = editable;
        IncludeInSlideCountHelp.Text = editable
            ? "This changes only the existing stored slide-count flag. Menu, review, advance and revisit settings stay unchanged."
            : "Available only outside Story View when the selected slide has one mapped direct true/false slide-count flag and no editor drafts.";
    }

    private void RestoreSlideCountCheck()
    {
        var loading = _loading; _loading = true;
        IncludeInSlideCountCheck.IsChecked = _slide?.IsIncludedInSlideCount == true;
        _loading = loading;
    }

    private void SlideCountInclusion_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (_busy || _storyView || _project == null || _slide == null)
        {
            RestoreSlideCountCheck(); return;
        }
        var desired = IncludeInSlideCountCheck.IsChecked == true;
        if (!ResolveDrafts()) { RestoreSlideCountCheck(); return; }
        var project = _project; var part = _slide.PartName; var objectId = _object?.Id; var layer = _layerId; var run = _runIndex;
        try
        {
            var current = project.Slides.SingleOrDefault(slide => slide.PartName == part)
                ?? throw new InvalidOperationException("The selected slide is no longer available.");
            if (!project.CanEditSlideCountInclusion(current))
                throw new NotSupportedException("This slide no longer has one mapped direct slide-count flag.");
            project.SetSlideIncludedInCount(current, desired);
            RefreshProject(part, objectId, layer, run);
            ErrorBanner.Visibility = Visibility.Collapsed; IncludeInSlideCountCheck.Focus();
            SetStatus(desired
                ? "Stored this slide as included in the player slide count. Menu, review, advance and revisit settings were not changed; Undo restores the flag."
                : "Stored this slide as excluded from the player slide count. Other slide properties were not changed; Undo restores the flag.");
        }
        catch (Exception error)
        {
            RefreshProject(part, objectId, layer, run);
            ShowError("Could not change slide-count inclusion", error);
        }
    }

    private void RefreshSlideReviewControl()
    {
        if (IncludeInReviewCheck == null || IncludeInReviewHelp == null) return;
        var editable = !_busy && !_storyView && !HasDrafts && _project?.CanEditSlideReviewInclusion(_slide) == true;
        IncludeInReviewCheck.IsEnabled = editable;
        IncludeInReviewHelp.Text = editable
            ? "This changes only the existing stored review flag. Menu, slide-count, advance and revisit settings stay unchanged."
            : "Available only outside Story View when the selected slide has one mapped direct true/false review-inclusion flag and no editor drafts.";
    }

    private void RestoreSlideReviewCheck()
    {
        var loading = _loading; _loading = true;
        IncludeInReviewCheck.IsChecked = _slide?.IsIncludedInReview == true;
        _loading = loading;
    }

    private void SlideReviewInclusion_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (_busy || _storyView || _project == null || _slide == null)
        {
            RestoreSlideReviewCheck(); return;
        }
        var desired = IncludeInReviewCheck.IsChecked == true;
        if (!ResolveDrafts()) { RestoreSlideReviewCheck(); return; }
        var project = _project; var part = _slide.PartName; var objectId = _object?.Id; var layer = _layerId; var run = _runIndex;
        try
        {
            var current = project.Slides.SingleOrDefault(slide => slide.PartName == part)
                ?? throw new InvalidOperationException("The selected slide is no longer available.");
            if (!project.CanEditSlideReviewInclusion(current))
                throw new NotSupportedException("This slide no longer has one mapped direct review-inclusion flag.");
            project.SetSlideIncludedInReview(current, desired);
            RefreshProject(part, objectId, layer, run);
            ErrorBanner.Visibility = Visibility.Collapsed; IncludeInReviewCheck.Focus();
            SetStatus(desired
                ? "Stored this slide as included in review. Menu, slide-count, advance and revisit settings were not changed; Undo restores the flag."
                : "Stored this slide as excluded from review. Other slide properties were not changed; Undo restores the flag.");
        }
        catch (Exception error)
        {
            RefreshProject(part, objectId, layer, run);
            ShowError("Could not change review inclusion", error);
        }
    }

    private void RefreshSlideNextTransitionControl()
    {
        if (UseNextTransitionCheck == null || UseNextTransitionHelp == null) return;
        var editable = !_busy && !_storyView && !HasDrafts && _project?.CanEditSlideNextTransitionUse(_slide) == true;
        UseNextTransitionCheck.IsEnabled = editable;
        UseNextTransitionHelp.Text = editable
            ? "This changes only the existing stored next-transition flag. Transition type, duration and playback stay unchanged."
            : "Available only outside Story View when the selected slide has one mapped direct true/false next-transition flag and no editor drafts.";
    }

    private void RestoreSlideNextTransitionCheck()
    {
        var loading = _loading; _loading = true;
        UseNextTransitionCheck.IsChecked = _slide?.UsesNextSlideTransition == true;
        _loading = loading;
    }

    private void SlideNextTransition_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (_busy || _storyView || _project == null || _slide == null)
        {
            RestoreSlideNextTransitionCheck(); return;
        }
        var desired = UseNextTransitionCheck.IsChecked == true;
        if (!ResolveDrafts()) { RestoreSlideNextTransitionCheck(); return; }
        var project = _project; var part = _slide.PartName; var objectId = _object?.Id; var layer = _layerId; var run = _runIndex;
        try
        {
            var current = project.Slides.SingleOrDefault(slide => slide.PartName == part)
                ?? throw new InvalidOperationException("The selected slide is no longer available.");
            if (!project.CanEditSlideNextTransitionUse(current))
                throw new NotSupportedException("This slide no longer has one mapped direct next-transition flag.");
            project.SetSlideUsesNextTransition(current, desired);
            RefreshProject(part, objectId, layer, run);
            ErrorBanner.Visibility = Visibility.Collapsed; UseNextTransitionCheck.Focus();
            SetStatus(desired
                ? "Enabled the stored next-slide transition flag. Transition type, duration and playback were not changed; Undo restores the flag."
                : "Disabled the stored next-slide transition flag. Other transition and slide data were not changed; Undo restores the flag.");
        }
        catch (Exception error)
        {
            RefreshProject(part, objectId, layer, run);
            ShowError("Could not change next-slide transition use", error);
        }
    }

    private void RefreshSlideAdvanceModeControl()
    {
        if (AdvanceAutomaticallyCheck == null || AdvanceAutomaticallyHelp == null) return;
        var editable = !_busy && !_storyView && !HasDrafts && _project?.CanEditSlideAdvanceMode(_slide) == true;
        AdvanceAutomaticallyCheck.IsEnabled = editable;
        AdvanceAutomaticallyHelp.Text = editable
            ? "This changes only the existing stored user/auto advance mode. Timing triggers and playback stay unchanged."
            : "Available only outside Story View when the selected slide has one mapped direct user/auto advance-mode flag and no editor drafts.";
    }

    private void RefreshSlideRevisitEvidence()
    {
        if (RevisitModeEvidenceText == null) return;
        var evidence = _project?.GetSlideRevisitModeEvidence(_slide);
        RevisitModeEvidenceText.Text = evidence == null
            ? "Stored revisit token unavailable or outside the closed source contract."
            : $"Stored revisit token: {evidence.SourceToken} (uninterpreted; reset/resume behavior is not executed).";
    }

    private void RefreshSlideTransitionEvidence()
    {
        if (TransitionEvidenceText == null) return;
        var evidence = _project?.GetSlideTransitionEvidence(_slide);
        TransitionEvidenceText.Text = evidence == null
            ? "Stored transition source unavailable or outside the closed evidence contract."
            : $"Stored transition source: {Counted.Of(evidence.TransitionAttributeCount, "attribute", "attributes")}, {Counted.Of(evidence.TransitionChildCount, "child", "children")}; zoom-duration token: {evidence.ZoomDurationSourceToken ?? "missing"} (uninterpreted).";
    }

    private void RestoreSlideAdvanceModeCheck()
    {
        var loading = _loading; _loading = true;
        AdvanceAutomaticallyCheck.IsChecked = _slide?.AdvancesAutomatically == true;
        _loading = loading;
    }

    private void SlideAdvanceMode_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (_busy || _storyView || _project == null || _slide == null)
        {
            RestoreSlideAdvanceModeCheck(); return;
        }
        var desired = AdvanceAutomaticallyCheck.IsChecked == true;
        if (!ResolveDrafts()) { RestoreSlideAdvanceModeCheck(); return; }
        var project = _project; var part = _slide.PartName; var objectId = _object?.Id; var layer = _layerId; var run = _runIndex;
        try
        {
            var current = project.Slides.SingleOrDefault(slide => slide.PartName == part)
                ?? throw new InvalidOperationException("The selected slide is no longer available.");
            if (!project.CanEditSlideAdvanceMode(current))
                throw new NotSupportedException("This slide no longer has one mapped direct user/auto advance-mode flag.");
            project.SetSlideAdvancesAutomatically(current, desired);
            RefreshProject(part, objectId, layer, run);
            ErrorBanner.Visibility = Visibility.Collapsed; AdvanceAutomaticallyCheck.Focus();
            SetStatus(desired
                ? "Stored automatic slide advance mode. No timing trigger was created and playback was not executed; Undo restores user advance."
                : "Stored user-controlled slide advance mode. Timing triggers and playback were not changed; Undo restores automatic advance.");
        }
        catch (Exception error)
        {
            RefreshProject(part, objectId, layer, run);
            ShowError("Could not change slide advance mode", error);
        }
    }
}
