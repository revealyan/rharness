using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Rharness.Desktop.Views;
using Rharness.Desktop.Views.Home;
using Rharness.Presentation.Notifications;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>
/// R0.4b: вложения в окне (features 1.5, 1.17, 1.18). Композер: скрепка, чипы (имя · размер · «✕» убирает), ошибка лимита красной строкой.
/// Транскрипт: эскиз картинки у реплики (Bitmap из байтов), клик — окно полного размера, Esc закрывает. Esc-возврат: реплика
/// из очереди снимается, чип возвращается в композер, тост «Сообщение не успело уйти».
/// </summary>
public sealed class ChatAttachmentsViewTests : HeadlessTest
{
    /// <summary>Настоящий PNG 64×40 (красный квадрат, синий круг) — Bitmap декодирует его в эскизе.</summary>
    private static readonly byte[] Png = TestPng.Render();

    private static string TempPng(string name)
    {
        var path = Path.Combine(Path.GetTempPath(), "rharness-r04b-" + Guid.NewGuid().ToString("N")[..8], name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Png);
        return path;
    }

    private static string[] ChipNames(Visual root) =>
        root.All<AttachmentChipView>(chip => chip.IsEffectivelyVisible).Select(chip => chip.FileName).ToArray();

    [Fact]
    public async Task Clip_adds_chips_cross_removes_and_thumbnail_opens_viewer_closed_by_escape()
    {
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        var png = TempPng("red.png");
        var txt = Path.ChangeExtension(png, ".txt");
        File.WriteAllText(txt, "привет");
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = SessionScenario.DraftWithProject(app);
            window.UpdateLayout();
            var composer = window.Find<ComposerView>()!;
            var clip = composer.Find<Button>(button => button.Name == "AttachButton")!;
            Assert.Contains("Ctrl+V", ToolTip.GetTip(clip) as string); // подсказка скрепки упоминает вставку
            Assert.Empty(ChipNames(composer));

            // файлы по путям (скрепка → пикер, drag&drop) — чипами: картинка и текст
            await composer.AddFilesAsync([png, txt]);
            window.UpdateLayout();
            Assert.Equal(["red.png", "red.txt"], ChipNames(composer));
            var imageChip = composer.All<AttachmentChipView>().First(chip => chip.FileName == "red.png");
            Assert.True(imageChip.IsImage);
            Assert.True(imageChip.IsRemovable);
            Assert.Equal("red.png", imageChip.Find<TextBlock>(text => text.Classes.Contains("meta"))!.Text); // имя на экране (находка живой проверки: биндинг шёл мимо контрола)
            Assert.Contains("Б", imageChip.SizeText);
            Assert.True(session.Composer.CanSend); // без текста — картинка отправляется
            window.Snapshot("r04-composer-attachments");

            // сверх лимита канала — красной строкой, чипа нет
            session.Composer.Error = null;
            var huge = Path.ChangeExtension(png, ".bin");
            await using (var sparse = new FileStream(huge, FileMode.Create, FileAccess.Write)) { sparse.SetLength(AttachmentLimits.MaxFileBytes + 1); }
            await composer.AddFilesAsync([huge]);
            window.UpdateLayout();
            Assert.StartsWith("Файл «red.bin»", session.Composer.Error);
            Assert.NotNull(window.VisibleText(session.Composer.Error!));
            Assert.Equal(2, ChipNames(composer).Length);

            // «✕» убирает чип
            var x = imageChip.Find<Button>(button => button.Command is not null && button.IsEffectivelyVisible)!;
            window.Click(x);
            window.UpdateLayout();
            Assert.Equal(["red.txt"], ChipNames(composer));
            Assert.Null(session.Composer.Error);
        });
    }

    [Fact]
    public async Task Thumbnail_in_transcript_opens_viewer_full_size_and_escape_closes()
    {
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = SessionScenario.DraftWithProject(app);
            window.UpdateLayout();
            var composer = window.Find<ComposerView>()!;
            await composer.AddFilesAsync([TempPng("shot.png")]);
            session.Composer.Text = "Что на картинке?";
            SessionScenario.ClickSend(window, session);
            await Ui.UntilAsync(() => session.SessionId == "s_1");
            await Ui.SettleAsync(app);
            window.UpdateLayout();

            var thumbnail = window.Find<ThumbnailView>(view => view.DataContext is TranscriptImageItem { HasData: true })!;
            var preview = Assert.IsType<Bitmap>(thumbnail.Find<Image>()!.Source);
            Assert.Equal((64, 40), (preview.PixelSize.Width, preview.PixelSize.Height));
            Assert.Equal((64.0, 40.0), (thumbnail.Find<Image>()!.MaxWidth, thumbnail.Find<Image>()!.MaxHeight)); // меньше 240 — в естественном размере, не растянута
            Assert.Contains("в полный размер", ToolTip.GetTip(thumbnail) as string);
            var message = session.Transcript.OfType<UserMessageItem>().Single();
            Assert.False(message.IsQueued); // черновик: старт, ход один — не в очереди
            window.Snapshot("r04-image-preview");

            window.Click(thumbnail); // окно «в полный размер»
            await Ui.Flush();
            var viewer = ImageViewerWindow.LastOpened;
            Assert.NotNull(viewer);
            Assert.Same(message.Images[0], viewer!.DataContext);
            Assert.Equal((64, 40), (viewer.Image!.PixelSize.Width, viewer.Image.PixelSize.Height));
            var full = viewer.Find<Image>()!;
            Assert.Equal((64.0, 40.0), (full.MaxWidth, full.MaxHeight)); // маленькую не растягивает до 1360×820 — окно по естественному размеру (находка живой проверки)
            viewer.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "\u001b");
            await Ui.Flush();
            Assert.Null(ImageViewerWindow.LastOpened);
        });
    }

    [Fact]
    public async Task Queued_message_returns_to_composer_with_chip_and_toast()
    {
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = await SessionScenario.StartedAsync(app, window);
            var composer = window.Find<ComposerView>()!;
            await composer.AddFilesAsync([TempPng("shot.png")]);
            session.Composer.Text = "Глянь";
            Assert.False(window.Button(session.SendCommand).IsEffectivelyVisible); // ход идёт: на месте отправки «Прервать» —
            window.Find<TextBox>(box => box.Watermark == "Написать агенту…")!.Focus(); // человек жмёт Enter в поле
            window.KeyPress(Key.Return, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            await Ui.UntilAsync(() => session.Transcript.OfType<UserMessageItem>().Count() == 2);
            await Ui.Flush();
            window.UpdateLayout();
            var queued = session.Transcript.OfType<UserMessageItem>().Last();
            Assert.True(queued.IsQueued);
            Assert.NotNull(window.VisibleText("в очереди — уйдёт харнесу после хода · Esc — вернуть"));
            Assert.Empty(ChipNames(composer));
            window.Snapshot("r04-queued");

            supervisor.Notify(Methods.SessionUserMessageReturned,
                """{"sessionId":"s_1","text":"Глянь","attachments":[{"name":"shot.png","mime":"image/png","sizeBytes":70}]}""");
            await Ui.UntilAsync(() => app.Toast.IsVisible);
            window.UpdateLayout();
            Assert.Equal("Глянь", session.Composer.Text);
            Assert.Equal(["shot.png"], ChipNames(composer)); // чип вернулся
            Assert.Equal(["Привет"], session.Transcript.OfType<UserMessageItem>().Select(item => item.Text).ToArray());
            Assert.NotNull(window.VisibleText(ToastTexts.MessageReturned));
            var toast = window.Find<ToastView>()!;
            Assert.True(toast.IsEffectivelyVisible);
            window.Snapshot("r04-returned");
            window.Click(window.Button(app.Toast.DismissCommand));
            await Ui.Flush();
            Assert.False(app.Toast.IsVisible);
        });
    }
}
