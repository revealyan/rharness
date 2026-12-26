using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Protocol.Tests;

/// <summary>R0.7: DTO файлов и git — имена enum на проводе (utf8bom, noNewline, untracked), время UTC с миллисекундами, необязательные поля читаются и без них.</summary>
public class FilesGitDtoTests
{
    [Fact]
    public void Дерево_Read_Image_Roundtrip()
    {
        Json.RoundtripIsEquivalent(
            """{"projectPath":"C:\\work\\app","depth":2}""", ProtocolJson.Wire.FilesTreeParams);
        Json.RoundtripIsEquivalent(
            """{"root":"C:\\work\\app","entries":[{"path":"src","kind":"dir","modifiedAt":"2026-12-26T10:00:00.000Z","ignored":false},{"path":"src/Program.cs","kind":"file","size":123,"modifiedAt":"2026-12-26T10:00:00.000Z","ignored":false},{"path":"node_modules","kind":"dir","ignored":true}],"truncated":true}""",
            ProtocolJson.Wire.FilesTreeResult);
        Json.RoundtripIsEquivalent(
            """{"projectPath":"C:\\work\\app","path":"README.md","maxBytes":4096}""", ProtocolJson.Wire.FilesReadParams);

        var text = JsonSerializer.Deserialize(
            """{"path":"README.md","size":10,"binary":false,"content":"Привет","encoding":"utf8bom","truncated":true,"language":"markdown"}""",
            ProtocolJson.Wire.FilesReadResult)!;
        Assert.Equal(("README.md", FileEncoding.Utf8Bom, "markdown", true), (text.Path, text.Encoding, text.Language, text.Truncated));
        var binary = JsonSerializer.Deserialize("""{"path":"a.png","size":3,"binary":true,"mime":"image/png"}""", ProtocolJson.Wire.FilesReadResult)!;
        Assert.Equal((true, "image/png", (string?)null), (binary.Binary, binary.Mime, binary.Content));

        Json.RoundtripIsEquivalent("""{"projectPath":"C:\\work\\app","path":"i.png","maxWidth":800}""", ProtocolJson.Wire.FilesImageParams);
        Json.RoundtripIsEquivalent("""{"mime":"image/png","base64":"AAAA","width":1,"height":1}""", ProtocolJson.Wire.FilesImageResult);
        Json.RoundtripIsEquivalent("""{"projectPath":"C:\\work\\app","paths":["src/a.cs"]}""", ProtocolJson.Wire.FilesChangedNotification);
    }

    [Fact]
    public void Статус_Дифф_Roundtrip_ИменаСтатусов()
    {
        const string status =
            """{"branch":"main","upstream":"origin/main","ahead":1,"behind":2,"changes":[{"path":"a.cs","status":"modified","staged":false},{"path":"new.cs","status":"added","staged":true},{"path":"r.cs","status":"renamed","staged":true,"oldPath":"old.cs"},{"path":"u.cs","status":"untracked","staged":false}]}""";
        Json.RoundtripIsEquivalent(status, ProtocolJson.Wire.GitStatusResult);
        var parsed = JsonSerializer.Deserialize(status, ProtocolJson.Wire.GitStatusResult)!;
        Assert.Equal([FileStatus.Modified, FileStatus.Added, FileStatus.Renamed, FileStatus.Untracked], parsed.Changes.Select(c => c.Status));
        Assert.Equal("old.cs", parsed.Changes[2].OldPath);

        const string diff =
            """{"files":[{"oldPath":"a.cs","newPath":"a.cs","binary":false,"hunks":[{"oldStart":1,"oldCount":1,"newStart":1,"newCount":2,"lines":[{"kind":"del","text":"x","oldNumber":1},{"kind":"add","text":"y","newNumber":1},{"kind":"noNewline","text":"No newline at end of file"}]}]},{"newPath":"n.cs","binary":true,"hunks":[]}],"additions":1,"deletions":1,"truncated":false}""";
        Json.RoundtripIsEquivalent(diff, ProtocolJson.Wire.GitDiffResult);
        var files = JsonSerializer.Deserialize(diff, ProtocolJson.Wire.GitDiffResult)!.Files;
        Assert.Equal(((string?)null, "n.cs"), (files[1].OldPath, files[1].NewPath));
        Assert.Equal([DiffLineKind.Del, DiffLineKind.Add, DiffLineKind.NoNewline], files[0].Hunks[0].Lines.Select(l => l.Kind));
        Assert.Equal(((int?)1, (int?)null), (files[0].Hunks[0].Lines[0].OldNumber, files[0].Hunks[0].Lines[0].NewNumber));
    }

    [Fact]
    public void Лог_Show_Ветки_Roundtrip_ВремяUTC()
    {
        const string log =
            """{"commits":[{"hash":"81c7a56d79d6d9fba4b699a8aac047bb62583332","shortHash":"81c7a56","parents":["0cf73d1","4401b52"],"author":"T","authoredAt":"2026-12-25T23:19:13.000Z","subject":"merge feat","stats":{"additions":1,"deletions":0,"files":1}},{"hash":"h2","shortHash":"h2","parents":[],"author":"T","authoredAt":"2026-12-25T23:19:12.000Z","subject":"first","body":"body line 1\nbody line 2","stats":{"additions":0,"deletions":0,"files":0}}],"nextCursor":"h2"}""";
        Json.RoundtripIsEquivalent(log, ProtocolJson.Wire.GitLogResult);
        var commits = JsonSerializer.Deserialize(log, ProtocolJson.Wire.GitLogResult)!.Commits;
        Assert.Equal(DateTimeKind.Utc, commits[0].AuthoredAt.Kind);
        Assert.Equal((string?)null, commits[0].Body);

        Json.RoundtripIsEquivalent(
            """{"commit":{"hash":"h1","shortHash":"h1","parents":[],"author":"T","authoredAt":"2026-12-25T23:19:12.000Z","subject":"s","stats":{"additions":0,"deletions":0,"files":0}},"diff":{"files":[],"additions":0,"deletions":0,"truncated":false}}""",
            ProtocolJson.Wire.GitShowResult);

        const string branches =
            """{"current":"main","detached":false,"branches":[{"name":"feat","tip":"4c88ea4","current":false,"lastCommitAt":"2026-12-25T23:19:13.000Z","subject":"feat"},{"name":"main","upstream":"origin/main","ahead":1,"behind":0,"current":true,"tip":"2b94662","lastCommitAt":"2026-12-25T23:20:04.000Z","subject":"r1"}]}""";
        Json.RoundtripIsEquivalent(branches, ProtocolJson.Wire.GitBranchesResult);
        var parsed = JsonSerializer.Deserialize(branches, ProtocolJson.Wire.GitBranchesResult)!.Branches;
        Assert.Equal(((string?)null, (int?)null), (parsed[0].Upstream, parsed[0].Ahead));
        Assert.Equal((1, 0), (parsed[1].Ahead, parsed[1].Behind));
    }

    [Fact]
    public void Params_БезНеобязательныхПолей_Читаются()
    {
        var diff = JsonSerializer.Deserialize("""{"projectPath":"C:\\p"}""", ProtocolJson.Wire.GitDiffParams)!;
        Assert.Equal(((string?)null, false, (int?)null), (diff.Path, diff.Staged, diff.ContextLines));
        var log = JsonSerializer.Deserialize("""{"projectPath":"C:\\p"}""", ProtocolJson.Wire.GitLogParams)!;
        Assert.Equal(((int?)null, (string?)null, (string?)null), (log.Limit, log.Path, log.Cursor));
        Assert.Equal("""{"projectPath":"C:\\p"}""", JsonSerializer.Serialize(log, ProtocolJson.Wire.GitLogParams)); // null-поля не пишутся
    }
}
