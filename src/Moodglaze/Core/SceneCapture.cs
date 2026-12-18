using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using Forms = System.Windows.Forms;

namespace Moodglaze.Core
{
    /// <summary>The one WebView2 environment Moodglaze uses: every page shares its browser and its settings.</summary>
    static class WebViewEnv
    {
        static Task<CoreWebView2Environment>? _env;

        public static Task<CoreWebView2Environment> GetAsync() => _env ??= CoreWebView2Environment.CreateAsync(null,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Moodglaze", "webview"),
            new CoreWebView2EnvironmentOptions(
                // the live page sits under the icons, which cover it; it must not think it's hidden and stop drawing
                "--disable-features=CalculateNativeWinOcclusion --disable-background-timer-throttling"));
    }

    /// <summary>
    /// Takes a picture of a scene that is rendered rather than painted (the 3D forest): the page draws one
    /// frame at the size asked for in a browser no one sees, and hands it back as a JPEG or PNG.
    /// </summary>
    static class SceneCapture
    {
        static readonly System.Threading.SemaphoreSlim OneAtATime = new(1, 1);

        /// <summary>Renders the scene whose scene.json is in this live folder, at w×h, into a file. Must run on the UI thread.</summary>
        public static async Task<bool> RenderAsync(string layersUrl, int w, int h, string file, double atSeconds = 40)
        {
            if (!LiveDesktop.Available || !PaintedArt.EnsureRuntime()) return false;
            await OneAtATime.WaitAsync();
            try { return await RenderOnceAsync(layersUrl, w, h, file, atSeconds); }
            finally { OneAtATime.Release(); }
        }

        static async Task<bool> RenderOnceAsync(string layersUrl, int w, int h, string file, double atSeconds)
        {
            if (File.Exists(file)) return true;
            var form = new HiddenForm();
            CoreWebView2Controller? view = null;
            try
            {
                var env = await WebViewEnv.GetAsync();
                view = await env.CreateCoreWebView2ControllerAsync(form.Handle);
                view.Bounds = new Rectangle(0, 0, 64, 64);
                var core = view.CoreWebView2;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.SetVirtualHostNameToFolderMapping(LiveDesktop.HostName, PaintedArt.Root, CoreWebView2HostResourceAccessKind.Allow);

                var done = new TaskCompletionSource<string>();
                core.WebMessageReceived += (_, e) => done.TrySetResult(e.TryGetWebMessageAsString() ?? "");
                core.NavigationCompleted += async (_, e) =>
                {
                    if (!e.IsSuccess) { done.TrySetResult("failed: page " + e.WebErrorStatus); return; }
                    var type = file.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg";
                    await core.ExecuteScriptAsync(
                        "moodglaze.ready.then(ok => { moodglaze.pause(true); " +
                        $"chrome.webview.postMessage(ok ? moodglaze.capture('{type}', .93) : 'failed: ' + moodglaze.failed); }})");
                };
                core.Navigate($"https://{LiveDesktop.HostName}/runtime/index.html?layers={Uri.EscapeDataString(layersUrl)}" +
                              $"&shot=1&size={w}x{h}&t={atSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)}");

                var finished = await Task.WhenAny(done.Task, Task.Delay(TimeSpan.FromSeconds(90)));
                if (finished != done.Task) { Diagnostics.Log("scene capture took too long"); return false; }
                var msg = done.Task.Result;
                int comma = msg.IndexOf(',');
                if (!msg.StartsWith("data:image/") || comma < 0) { Diagnostics.Log("scene capture " + msg); return false; }

                var bytes = Convert.FromBase64String(msg[(comma + 1)..]);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                var tmp = file + ".tmp";
                await File.WriteAllBytesAsync(tmp, bytes);
                File.Move(tmp, file, true);
                return true;
            }
            catch (Exception ex)
            {
                Diagnostics.Log("scene capture failed: " + ex.Message);
                return false;
            }
            finally
            {
                try { view?.Close(); } catch (Exception) { }
                form.Dispose();
            }
        }

        /// <summary>A window far off screen that is never shown: just somewhere for the browser to live.</summary>
        sealed class HiddenForm : Forms.Form
        {
            public HiddenForm()
            {
                FormBorderStyle = Forms.FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = Forms.FormStartPosition.Manual;
                Bounds = new Rectangle(-32000, -32000, 64, 64);
                _ = Handle;
            }
            protected override bool ShowWithoutActivation => true;
            protected override Forms.CreateParams CreateParams
            {
                get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80; return cp; }
            }
        }
    }
}
