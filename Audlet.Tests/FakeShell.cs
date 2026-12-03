using Audlet.Library;
using Audlet.ViewModels;

namespace Audlet.Tests;

// The window side as a test drives it: prompts and pickers answer with Answer, and Confirm keeps the text it was shown
// and answers with Confirms.
internal sealed class FakeShell : IShell
{
    public string? Answer { get; set; }
    public bool Confirms { get; set; }
    public List<string> Confirmed { get; } = [];
    public bool CancelByDefault { get; private set; }

    public string? Ask(string title, string prompt, string initial = "") => Answer;
    public string? PickFolder(string title, string? initialDirectory = null) => Answer;
    public string? PickFile(string? title, string filter) => Answer;
    public string? PickSaveFile(string title, string filter, string fileName) => Answer;
    public (CoverCandidate Pick, bool ApplyDescription)? FindCover(string title, string author) => null;
    public bool Confirm(string text, string caption, bool cancelByDefault = false) { Confirmed.Add(text); CancelByDefault = cancelByDefault; return Confirms; }
    public void ApplyTheme(string name) { }
    public void Shutdown() { }
}
