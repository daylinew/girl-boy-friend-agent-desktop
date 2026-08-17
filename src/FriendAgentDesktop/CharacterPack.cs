using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FriendAgentDesktop
{
    internal sealed class CharacterPackManifest
    {
        public string id { get; set; }
        public string name { get; set; }
        public string version { get; set; }
        public string author { get; set; }
        public string license { get; set; }
        public Dictionary<string, string> actions { get; set; }
    }

    internal static class CharacterPackLoader
    {
        private static readonly string[] RequiredActions =
        {
            "idle", "morning", "cheer", "lunch", "stretch",
            "go-home", "overtime", "sleepy"
        };

        public static Dictionary<string, ImageSource> Load(out string packName)
        {
            string manifestPath = ResolveManifestPath();
            if (!string.IsNullOrWhiteSpace(manifestPath) && File.Exists(manifestPath))
            {
                try
                {
                    Dictionary<string, ImageSource> loaded = LoadManifest(manifestPath, out packName);
                    PetLog.Write("Character pack loaded: " + packName);
                    return loaded;
                }
                catch (Exception ex)
                {
                    PetLog.Write("Character pack rejected: " + ex.Message);
                }
            }

            packName = "Built-in vector placeholder";
            Dictionary<string, ImageSource> fallback = new Dictionary<string, ImageSource>();
            foreach (string action in RequiredActions)
            {
                fallback[action] = CreatePlaceholder(action);
            }
            return fallback;
        }

        private static Dictionary<string, ImageSource> LoadManifest(string manifestPath,
            out string packName)
        {
            string json = File.ReadAllText(manifestPath);
            JavaScriptSerializer serializer = new JavaScriptSerializer
            {
                MaxJsonLength = 1024 * 1024
            };
            CharacterPackManifest manifest = serializer.Deserialize<CharacterPackManifest>(json);
            if (manifest == null || string.IsNullOrWhiteSpace(manifest.id) ||
                string.IsNullOrWhiteSpace(manifest.name) || manifest.actions == null)
            {
                throw new InvalidDataException("manifest.json 缺少 id、name 或 actions。");
            }

            string baseDirectory = Path.GetDirectoryName(Path.GetFullPath(manifestPath));
            string basePrefix = baseDirectory.TrimEnd(Path.DirectorySeparatorChar) +
                Path.DirectorySeparatorChar;
            Dictionary<string, ImageSource> result = new Dictionary<string, ImageSource>();
            foreach (string action in RequiredActions)
            {
                string relativePath;
                if (!manifest.actions.TryGetValue(action, out relativePath) ||
                    string.IsNullOrWhiteSpace(relativePath))
                {
                    throw new InvalidDataException("动作缺失：" + action);
                }
                if (!string.Equals(Path.GetExtension(relativePath), ".png",
                    StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("动作文件必须是 PNG：" + action);
                }

                string fullPath = Path.GetFullPath(Path.Combine(baseDirectory, relativePath));
                if (!fullPath.StartsWith(basePrefix, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("动作路径不能离开角色包目录：" + action);
                }
                if (!File.Exists(fullPath))
                {
                    throw new FileNotFoundException("找不到动作图片：" + action, fullPath);
                }
                result[action] = LoadPng(fullPath);
            }

            packName = manifest.name + " " + (manifest.version ?? string.Empty);
            return result;
        }

        private static string ResolveManifestPath()
        {
            string environmentPath = Environment.GetEnvironmentVariable(
                "FRIEND_AGENT_CHARACTER_PACK");
            if (!string.IsNullOrWhiteSpace(environmentPath))
            {
                string expanded = Environment.ExpandEnvironmentVariables(environmentPath);
                return Directory.Exists(expanded)
                    ? Path.Combine(expanded, "manifest.json")
                    : expanded;
            }

            string executableDirectory = Path.GetDirectoryName(
                Assembly.GetExecutingAssembly().Location);
            string besideExecutable = Path.Combine(executableDirectory, "character-pack.json");
            if (File.Exists(besideExecutable))
            {
                return besideExecutable;
            }
            return Path.Combine(executableDirectory, "character-pack", "manifest.json");
        }

        private static BitmapImage LoadPng(string path)
        {
            using (FileStream stream = File.OpenRead(path))
            {
                BitmapImage image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                return image;
            }
        }

        private static ImageSource CreatePlaceholder(string action)
        {
            DrawingVisual visual = new DrawingVisual();
            using (DrawingContext drawing = visual.RenderOpen())
            {
                Brush outline = new SolidColorBrush(Color.FromRgb(91, 166, 154));
                Brush fill = new SolidColorBrush(Color.FromArgb(235, 239, 252, 248));
                Pen pen = new Pen(outline, 8.0);
                drawing.DrawEllipse(fill, pen, new Point(256, 210), 115, 115);
                drawing.DrawRoundedRectangle(fill, pen,
                    new Rect(116, 330, 280, 330), 90, 90);
                drawing.DrawLine(pen, new Point(156, 405), new Point(65, 520));
                drawing.DrawLine(pen, new Point(356, 405), new Point(447, 520));

                FormattedText text = new FormattedText(
                    action,
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"),
                    30,
                    new SolidColorBrush(Color.FromRgb(54, 83, 81)),
                    1.0);
                drawing.DrawText(text, new Point(256 - text.Width / 2, 695));
            }

            RenderTargetBitmap bitmap = new RenderTargetBitmap(
                512, 768, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }
    }
}
