using FluentAssertions;
using Precisio.Core.Macros;
using static Precisio.Core.Tests.Macros.MacroBuilders;

namespace Precisio.Core.Tests.Macros;

public class MacroDocumentTests
{
    private const string FilePath = @"C:\m\isi-formulir.precisio";

    [Fact]
    public void New_is_empty_clean_and_unsaveable()
    {
        MacroDocument document = MacroDocument.New();

        document.Macro.Steps.Should().BeEmpty();
        document.Path.Should().BeNull();
        document.FileName.Should().BeNull();
        document.IsDirty.Should().BeFalse();
        document.CanSave.Should().BeFalse();
    }

    [Fact]
    public void Opened_keeps_path_and_is_clean()
    {
        Macro macro = Macro(Wait(1000));
        MacroDocument document = MacroDocument.Opened(FilePath, macro);

        document.Macro.Should().Be(macro);
        document.Path.Should().Be(FilePath);
        document.FileName.Should().Be("isi-formulir.precisio");
        document.IsDirty.Should().BeFalse();
        document.CanSave.Should().BeFalse();
    }

    [Fact]
    public void Change_marks_dirty_and_allows_save()
    {
        MacroDocument document = MacroDocument.Opened(FilePath, Macro(Wait(1000)));
        Macro changed = Macro(Wait(2000));

        document.Change(changed);

        document.Macro.Should().Be(changed);
        document.IsDirty.Should().BeTrue();
        document.CanSave.Should().BeTrue();
    }

    [Fact]
    public void Saved_as_sets_the_path_and_clears_dirty()
    {
        MacroDocument document = MacroDocument.Opened(FilePath, Macro(Wait(1000)));
        document.Change(Macro(Wait(2000)));

        document.SavedAs(@"C:\m\baru.precisio");

        document.Path.Should().Be(@"C:\m\baru.precisio");
        document.FileName.Should().Be("baru.precisio");
        document.IsDirty.Should().BeFalse();
        document.CanSave.Should().BeFalse();
    }

    [Fact]
    public void An_unsaved_non_empty_macro_can_be_saved()
    {
        MacroDocument document = MacroDocument.New();
        document.Change(Macro(Wait(1000)));
        document.CanSave.Should().BeTrue();

        document.SavedAs(FilePath);

        document.CanSave.Should().BeFalse();
    }

    [Fact]
    public void Restore_puts_back_macro_and_dirty_flag()
    {
        Macro original = Macro(Wait(1000));
        MacroDocument document = MacroDocument.Opened(FilePath, original);
        document.Change(Macro(Wait(2000)));

        document.Restore(original, isDirty: false);

        document.Macro.Should().Be(original);
        document.IsDirty.Should().BeFalse();
        document.Path.Should().Be(FilePath);
    }

    [Fact]
    public void Restore_can_keep_the_document_dirty()
    {
        MacroDocument document = MacroDocument.Opened(FilePath, Macro(Wait(1000)));
        Macro edited = Macro(Wait(1500));
        document.Change(edited);
        document.Change(Macro(Wait(2000)));

        document.Restore(edited, isDirty: true);

        document.Macro.Should().Be(edited);
        document.IsDirty.Should().BeTrue();
    }
}
