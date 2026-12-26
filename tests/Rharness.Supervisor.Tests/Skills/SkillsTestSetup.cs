using System.IO.Compression;
using System.Net;
using System.Text;
using Rharness.Supervisor.Skills;
using Rharness.Supervisor.Tests.Accounts;
using Rharness.Supervisor.Tests.Harnesses;

namespace Rharness.Supervisor.Tests.Skills;

/// <summary>
/// Блок Skills на фейках: файловая система в памяти (архивы, витрина, installed.json), индекс и zipball — http-заглушка,
/// часы управляемые (кэш индекса 5 минут). Zip-архивы собираются в памяти настоящим ZipArchive.
/// </summary>
internal sealed class SkillsTestSetup
{
    public const string Root = @"C:\rharness-data-test";

    public const string SkillsSh = """{"query":"pdf","searchType":"fuzzy","skills":[{"id":"anthropics/skills/pdf","source":"anthropics/skills","skillId":"pdf","name":"pdf","installs":257928},{"id":"vercel-labs/json-render/react-pdf","source":"vercel-labs/json-render","skillId":"react-pdf","name":"react-pdf","installs":2565}]}""";

    public const string PdfSkill = "---\nname: pdf\ndescription: Work with PDF files\n---\nИнструкции для pdf.\n";

    public const string Zipball = "https://api.github.com/repos/anthropics/skills/zipball";

    public static byte[] AnthropicZipball { get; } = Zip(
        ("anthropics-skills-abc123/README.md", "# skills"),
        ("anthropics-skills-abc123/skills/xlsx/SKILL.md", "---\nname: xlsx\n---\nxlsx\n"),
        ("anthropics-skills-abc123/skills/pdf/SKILL.md", PdfSkill),
        ("anthropics-skills-abc123/skills/pdf/scripts/read.py", "print('pdf')"));

    public TestFileSystem FileSystem { get; } = new();

    public CapturingHttpHandler Http { get; }

    public DateTimeOffset Now { get; set; } = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    public SkillsBlock Block { get; }

    public SkillsMethods Methods => Block.Methods;

    /// <summary>Корень для --add-dir.</summary>
    public string SkillsRoot => Block.Store.Root;

    public SkillsTestSetup(Func<HttpRequestMessage, HttpResponseMessage>? respond = null, TimeSpan? timeout = null)
        : this(new CapturingHttpHandler(request => Task.FromResult((respond ?? Respond)(request))), timeout)
    {
    }

    /// <summary>Любой обработчик (например, зависающий — для таймаута); запросы видны только у CapturingHttpHandler.</summary>
    public SkillsTestSetup(HttpMessageHandler handler, TimeSpan? timeout = null)
    {
        Http = handler as CapturingHttpHandler ?? new CapturingHttpHandler(_ => throw new InvalidOperationException("не используется"));
        Block = new SkillsBlock(FileSystem, new FakePathProvider(Root), () => new HttpClient(handler, disposeHandler: false), timeout, () => Now);
    }

    /// <summary>Индекс skills.sh для поиска, zipball репозитория anthropics/skills — иначе 404.</summary>
    public static HttpResponseMessage Respond(HttpRequestMessage request) => request.RequestUri!.AbsoluteUri switch
    {
        "https://skills.sh/api/search?q=pdf" => new(HttpStatusCode.OK) { Content = new StringContent(SkillsSh, Encoding.UTF8, "application/json") },
        Zipball => new(HttpStatusCode.OK) { Content = new ByteArrayContent(AnthropicZipball) },
        _ => new(HttpStatusCode.NotFound) { Content = new StringContent("{\"message\":\"Not Found\"}") },
    };

    public static HttpResponseMessage Bytes(byte[] bytes) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };

    public string RegistryJson
    {
        get => FileSystem.FileExists(Block.Registry.RegistryFile) ? FileSystem.ReadAllText(Block.Registry.RegistryFile) : string.Empty;
        set => FileSystem.WriteAllText(Block.Registry.RegistryFile, value);
    }

    public string ViewPath(string id) => Path.Combine(SkillsRoot, ".claude", "skills", SkillIds.DirectoryName(id));

    public string Text(string path) => FileSystem.ReadAllText(path);

    public bool Exists(string path) => FileSystem.FileExists(path) || FileSystem.DirectoryExists(path);

    /// <summary>Zip в памяти: пути с <c>/</c>, текст UTF-8.</summary>
    public static byte[] Zip(params (string Path, string Text)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, text) in entries)
            {
                using var entry = archive.CreateEntry(path).Open();
                var bytes = Encoding.UTF8.GetBytes(text);
                entry.Write(bytes, 0, bytes.Length);
            }
        }

        return stream.ToArray();
    }

    public static byte[] ZipSkill(string skillMd, string prefix = "rh-check/") => Zip((prefix + "SKILL.md", skillMd));
}
