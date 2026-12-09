using Audlet.Library;
using Audlet.Models;

namespace Audlet.Tests;

public class LibraryScannerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wap-scan-" + Guid.NewGuid().ToString("N"));

    public LibraryScannerTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, true);

    private void Touch(params string[] parts)
    {
        var p = Path.Combine([_root, .. parts]);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, "");
    }

    private static FileMeta Meta(string path) => new(60, Path.GetFileNameWithoutExtension(path), null, "Author", []);

    // A drive chosen as the library folder holds folders the user may not read, such as System Volume Information.
    [Fact]
    public void AnUnreadableFolderIsPassedOverAndTheRestIsScanned()
    {
        Touch("Dune", "01.mp3");
        Touch("Locked", "Emma", "01.mp3");
        var locked = new DirectoryInfo(Path.Combine(_root, "Locked"));
        var acl = locked.GetAccessControl();
        var deny = new System.Security.AccessControl.FileSystemAccessRule(System.Security.Principal.WindowsIdentity.GetCurrent().User!,
            System.Security.AccessControl.FileSystemRights.ListDirectory, System.Security.AccessControl.AccessControlType.Deny);
        acl.AddAccessRule(deny);
        locked.SetAccessControl(acl);
        try
        {
            Assert.Equal(["Dune"], new LibraryScanner(Meta).Scan([_root]).Select(b => b.Title));
        }
        finally
        {
            acl.RemoveAccessRule(deny);
            locked.SetAccessControl(acl);
        }
    }

    [Fact]
    public void AFolderThatGoesAwayDuringTheScanIsPassedOver()
    {
        Touch("A", "01.mp3"); Touch("B", "01.mp3"); Touch("C", "01.mp3");
        var scanner = new LibraryScanner(path =>
        {
            if (path.Contains(@"\A\")) Directory.Delete(Path.Combine(_root, "B"), true);   // a network drop or another program
            return Meta(path);
        });

        Assert.Equal(["A", "C"], scanner.Scan([_root]).Select(b => b.Title));
    }

    [Theory]
    [InlineData("$RECYCLE.BIN")]
    [InlineData("System Volume Information")]
    public void TheRecycleBinAndSystemFolderOnADriveAreNotScanned(string name)
    {
        Touch("Dune", "01.mp3");
        Touch(name, "S-1-5-21", "$R1.mp3");
        File.SetAttributes(Path.Combine(_root, name), FileAttributes.Hidden | FileAttributes.System | FileAttributes.Directory);

        Assert.Equal(["Dune"], new LibraryScanner(Meta).Scan([_root]).Select(b => b.Title));
    }

    // A share with Samba's "map system", or a folder given its own icon in Explorer, marks book folders System.
    [Fact]
    public void ABookFolderMarkedSystemIsScanned()
    {
        Touch("Dune", "01.mp3");
        Touch("Emma", "01.mp3");
        File.SetAttributes(Path.Combine(_root, "Emma"), FileAttributes.System | FileAttributes.Directory);

        Assert.Equal(["Dune", "Emma"], new LibraryScanner(Meta).Scan([_root]).Select(b => b.Title));
    }

    [Fact]
    public void FolderWithAudioIsOneBookIncludingSubfolders()
    {
        Touch("Dune", @"CD1", "01.mp3"); Touch("Dune", @"CD1", "02.mp3"); Touch("Dune", @"CD2", "01.mp3");
        Touch("Dune", "cover.jpg");
        Touch("Dune", "notes.txt");
        var books = new LibraryScanner(Meta).Scan([_root]);
        var dune = Assert.Single(books);
        Assert.Equal(Path.Combine(_root, "Dune"), dune.Id);
        Assert.Equal([@"CD1\01.mp3", @"CD1\02.mp3", @"CD2\01.mp3"], dune.Files.Select(f => Path.GetRelativePath(dune.Id, f.Path)));
        Assert.Equal(180, dune.TotalDurationSec);
        Assert.Equal(3, dune.Chapters.Count);
        Assert.Equal(new Chapter("02", 1, 0, 60), dune.Chapters[1]);
    }

    [Fact]
    public void GroupingFolderIsNotABookAndBecomesBreadcrumb()
    {
        Touch("Weir", "Hail Mary", "a.m4b"); Touch("Weir", "Martian", "b.m4b");
        var books = new LibraryScanner(Meta).Scan([_root]).OrderBy(b => b.Id).ToList();
        Assert.Equal(2, books.Count);
        Assert.Equal("Weir", books[0].Breadcrumb);
        Assert.Equal("Hail Mary", books[0].Title);
    }

    [Fact]
    public void LooseFileNextToBookFoldersIsItsOwnBook()
    {
        Touch("Piranesi.m4b"); Touch("Dune", "01.mp3");
        var books = new LibraryScanner(Meta).Scan([_root]).OrderBy(b => b.Id).ToList();
        Assert.Equal(2, books.Count);
        Assert.Equal(Path.Combine(_root, "Piranesi.m4b"), books[1].Id);
        Assert.Equal("Piranesi", books[1].Title);
    }

    [Fact]
    public void CompanionsAreTheTextPdfAndSubtitleFilesBesideTheBook()
    {
        Touch("Dune", "01.mp3"); Touch("Dune", "notes.txt"); Touch("Dune", "map.pdf"); Touch("Dune", "cover.jpg");
        Touch("Piranesi.m4b"); Touch("Piranesi.srt"); Touch("Other.txt");
        var books = new LibraryScanner(Meta).Scan([_root]).OrderBy(b => b.Id).ToList();
        Assert.Equal(["map.pdf", "notes.txt"], books[0].Companions.Select(Path.GetFileName));
        Assert.Equal(["Piranesi.srt"], books[1].Companions.Select(Path.GetFileName));
    }

    [Fact]
    public void FilesSortNaturally()
    {
        Touch("B", "2.mp3"); Touch("B", "10.mp3"); Touch("B", "1.mp3");
        var b = new LibraryScanner(Meta).Scan([_root]).Single();
        Assert.Equal(["1.mp3", "2.mp3", "10.mp3"], b.Files.Select(f => Path.GetFileName(f.Path)));
    }

    [Fact]
    public void TagChaptersAreOffsetPerFile()
    {
        Touch("C", "1.m4b"); Touch("C", "2.m4b");
        FileMeta WithChapters(string p) => new(100, "T", "Album", "A", [new Chapter("x", 0, 0, 50), new Chapter("y", 0, 50, 100)]);
        var b = new LibraryScanner(WithChapters).Scan([_root]).Single();
        Assert.Equal(4, b.Chapters.Count);
        Assert.Equal(new Chapter("y", 1, 50, 100), b.Chapters[3]);
        Assert.Equal("Album", b.Title);
    }

    [Fact]
    public void LooseFileBecomesItsOwnBook()
    {
        Touch("Elsewhere", "Piranesi.m4b"); Touch("Elsewhere", "Other.m4b"); Touch("Lib", "Dune", "01.mp3");
        var loose = Path.Combine(_root, "Elsewhere", "Piranesi.m4b");
        var books = new LibraryScanner(Meta).Scan([Path.Combine(_root, "Lib")], looseFiles: [loose, Path.Combine(_root, "missing.mp3")]);
        Assert.Equal(2, books.Count);
        var piranesi = books.Single(b => b.Id == loose);
        Assert.Equal("Piranesi", piranesi.Title);
        Assert.Equal("", piranesi.Breadcrumb);
        Assert.Single(piranesi.Files);
    }

    [Fact]
    public void CoverFilePreference()
    {
        Touch("D", "zzz.png"); Touch("D", "Folder.JPG"); Touch("D", "01.mp3");
        Assert.Equal("Folder.JPG", Path.GetFileName(AudioExtensions.PickCoverFile(Path.Combine(_root, "D"))));
        Touch("E", "b.png"); Touch("E", "a.webp"); Touch("E", "01.mp3");
        Assert.Equal("a.webp", Path.GetFileName(AudioExtensions.PickCoverFile(Path.Combine(_root, "E"))));
    }

    [Fact]
    public void TheNarratorComesFromTheFirstFile()
    {
        Touch("Dune", "01.mp3");
        Touch("Dune", "02.mp3");
        var dune = new LibraryScanner(p => Meta(p) with { Narrator = p.EndsWith("01.mp3") ? "Scott Brick" : "Someone Else" }).Scan([_root]).Single();
        Assert.Equal("Scott Brick", dune.Narrator);
        Assert.Null(new LibraryScanner(Meta).Scan([_root]).Single().Narrator);
    }
}
