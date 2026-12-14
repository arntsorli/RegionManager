using RegionManager.Core;

namespace RegionManager.Tests;

public class LayoutEditingTests
{
    [Fact]
    public void ColumnDraftMatchesDefaultBeforeFirstSaveAndDoesNotChangeTheFallback()
    {
        var areas = AreaLayouts.Defaults()[0].Areas;
        var draft = ResolutionLayout.CreateDraft(1920, 1080, areas);
        var work = new ScreenRect(-1920, 48, 1920, 1032);
        Assert.Equal(areas.Select(a => a.ToPixels(work)), draft.Root.PixelRegions(work).Select(r => r.Bounds));
        draft.Root.SetRatio(draft.Root.Id, .5);
        Assert.Equal(.25, areas[0].Width);
    }

    [Fact]
    public void FreehandFallbackDoesNotBecomeAPartialColumnLayout()
    {
        var areas = AreaLayouts.Defaults()[0].Areas;
        areas[1].X = .2;
        Assert.True(ResolutionLayout.CreateDraft(1920, 1080, areas).Root.IsLeaf);
        areas[1].X = .25;
        areas[2].Height = .5;
        Assert.True(ResolutionLayout.CreateDraft(1920, 1080, areas).Root.IsLeaf);
    }

    [Fact]
    public void DraftAndCandidateDoNotMutateSavedLayoutsOrShareTheirNodes()
    {
        var draft = ResolutionLayout.CreateDraft(1920, 1080, AreaLayouts.Defaults()[0].Areas);
        var active = new ResolutionLayouts().WithActive(draft, " Work ");
        var original = Assert.Single(active.Layouts);
        Assert.Equal("Work", original.Name);
        var edit = original.Copy();
        edit.Root.RemoveSplit(edit.Root.Id);
        Assert.False(original.Root.IsLeaf);
        var updated = active.WithActive(edit, "Home");
        var replacement = Assert.Single(updated.Layouts);
        Assert.Equal(original.Id, replacement.Id);
        Assert.True(replacement.Root.IsLeaf);
        Assert.Equal("Work", original.Name);
        edit.Root.Split(edit.Root.Id, SplitAxis.Horizontal);
        Assert.True(replacement.Root.IsLeaf);
        Assert.Throws<InvalidDataException>(() => active.WithActive(new() { Width = 1920, Height = 1080 }, "work"));
        Assert.True(original.IsActive);
    }

    [Fact]
    public void RemovingAnAlternativeOnlyChangesTheAffectedResolution()
    {
        var layouts = new ResolutionLayouts()
            .WithActive(new() { Width = 1920, Height = 1080 }, "One")
            .WithActive(new() { Width = 1920, Height = 1080 }, "Two")
            .WithActive(new() { Width = 2560, Height = 1440 }, "One");
        var first = layouts.Layouts[0].Id;
        var second = layouts.Layouts[1].Id;
        Assert.Equal(second, layouts.Without(first).Find(1920, 1080)!.Id);
        var updated = layouts.Without(second);
        Assert.Equal(first, updated.Find(1920, 1080)!.Id);
        Assert.Equal(second, layouts.Find(1920, 1080)!.Id);
        var last = updated.Without(first);
        Assert.Null(last.Find(1920, 1080));
        Assert.Equal(layouts.Layouts[2].Id, last.Find(2560, 1440)!.Id);
        Assert.Throws<InvalidDataException>(() => last.Without(first));
    }

    [Fact]
    public void FailedFirstRunWriteKeepsExistingDataAndRemovesTemporaryFile()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "layouts.json");
        try
        {
            File.WriteAllText(path, "original");
            Assert.Throws<IOException>(() => JsonFile.Save(path, new ResolutionLayouts(), overwrite: false));
            Assert.Equal("original", File.ReadAllText(path));
            Assert.Single(directory.GetFiles());
        }
        finally { directory.Delete(true); }
    }
}
