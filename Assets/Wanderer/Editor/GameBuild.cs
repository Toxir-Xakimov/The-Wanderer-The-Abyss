using System.IO;
using UnityEditor;
using UnityEngine;

namespace Wanderer.EditorTools
{
    /// <summary>Wanderer > Build Game (.exe): the standalone Windows build in Build/Wanderer.exe.</summary>
    public static class GameBuild
    {
        [MenuItem("Wanderer/Build Game (.exe)")]
        public static void Build()
        {
            PlayerSettings.productName = "Wanderer";
            PlayerSettings.companyName = "Wanderer";
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            // every scene the game uses, in a fixed order (the title screen first); the list is rebuilt here so a scene
            // built in another Unity run (the opening film) can't be left out
            var order = new[] { "Menu", "Intro", "LaunchPad", "KeplerAsh", "Earth", "Umbra", "Glacia", "Cinder", "Verdis", "Space" };
            var list = new System.Collections.Generic.List<string>();
            foreach (var n in order) { string p = "Assets/Wanderer/Scenes/" + n + ".unity"; if (File.Exists(p)) list.Add(p); }
            EditorBuildSettings.scenes = list.ConvertAll(p => new EditorBuildSettingsScene(p, true)).ToArray();
            AssetDatabase.SaveAssets();
            var scenes = list.ToArray();
            Debug.Log("Wanderer build scenes: " + string.Join(", ", scenes));
            var rep = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = "Build/Wanderer.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            });
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/exe_build.txt", rep.summary.result + " errors=" + rep.summary.totalErrors + " size=" + rep.summary.totalSize + " time=" + rep.summary.totalTime);
            Debug.Log("Wanderer build: " + rep.summary.result);
        }

        /// <summary>A real Windows shortcut to the built game on the desktop (replaces the old link-style one).</summary>
        [MenuItem("Wanderer/Make Desktop Shortcut")]
        public static void Shortcut()
        {
            string exe = Path.GetFullPath("Build/Wanderer.exe");
            string desk = System.Environment.GetFolderPath(System.Environment.SpecialFolder.DesktopDirectory);
            string lnk = Path.Combine(desk, "Wanderer.lnk");
            string ps = "$s=(New-Object -ComObject WScript.Shell).CreateShortcut('" + lnk + "');$s.TargetPath='" + exe + "';" +
                        "$s.WorkingDirectory='" + Path.GetDirectoryName(exe) + "';$s.IconLocation='" + exe + ",0';$s.Save()";
            var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell.exe", "-NoProfile -Command \"" + ps + "\"")
            { UseShellExecute = false, CreateNoWindow = true });
            p.WaitForExit(20000);
            string url = Path.Combine(desk, "Wanderer.url");
            if (File.Exists(lnk) && File.Exists(url)) File.Delete(url);    // the old link-style shortcut opened a browser
            Debug.Log("Wanderer shortcut: " + (File.Exists(lnk) ? lnk : "failed"));
        }
    }
}
