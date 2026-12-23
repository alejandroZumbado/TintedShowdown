// Run once: Tinted Showdown → Build WebGL
// Also invoked headless via: Unity.exe -batchmode -quit -executeMethod WebGLBuildScript.Build
// CrazyGames zip:            Unity.exe -batchmode -quit -executeMethod WebGLBuildScript.BuildCrazyGames

using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class WebGLBuildScript
{
    // GitHub Pages working copy (its own git repo): deploying = commit+push there.
    private const string OutputPath = @"E:\Users\Alejandro\Opal\Builds\Tinten Showdown";

    // CrazyGames gets its OWN folder, never the Pages repo: building there would leave the
    // live site's working copy changed by a build nobody decided to publish.
    private const string CrazyGamesOutputPath = @"E:\Users\Alejandro\Opal\Builds\Tinted Showdown CrazyGames";
    private const string CrazyGamesZip = @"E:\Users\Alejandro\Opal\Builds\TintedShowdown_CrazyGames.zip";

    // Local test build (invite links, Playwright): own folder, never published.
    private const string LocalTestOutputPath = @"E:\Users\Alejandro\Opal\Builds\Tinted Showdown WebGL test";
    private const string CrazyGamesDefine = "CRAZYGAMES_SDK";

    [MenuItem("Tinted Showdown/Build WebGL")]
    public static void Build()
    {
        if (!BuildTo(OutputPath)) EditorApplication.Exit(1);
    }

    /// <summary>
    /// Same WebGL build (it detects CrazyGames at runtime, see CrazyPortal) into a separate
    /// folder, then zipped for upload to the CrazyGames Developer Portal (Alejandro uploads).
    /// </summary>
    [MenuItem("Tinted Showdown/Build WebGL + zip CrazyGames")]
    public static void BuildCrazyGames()
    {
        if (!BuildTo(CrazyGamesOutputPath)) { EditorApplication.Exit(1); return; }
        try
        {
            ZipFolder(CrazyGamesOutputPath, CrazyGamesZip);
            Debug.Log($"[WebGLBuild] Zip CrazyGames: {CrazyGamesZip} ({new FileInfo(CrazyGamesZip).Length / (1024 * 1024)} MB)");
        }
        catch (IOException e)
        {
            Debug.LogError($"[WebGLBuild] Zip falló: {e.Message}");
            EditorApplication.Exit(1);
        }
    }

    /// <summary>
    /// WebGL build WITHOUT the CrazyGames SDK, for local tests of the non-portal web flow
    /// (e.g. ?sala= invite links). With the SDK, localhost counts as "on the portal" and any
    /// other host is SiteLocked, so the Pages behavior can't be tested locally otherwise.
    /// The define is removed only for this build and restored after.
    /// </summary>
    public static void BuildLocalTest()
    {
        var target = UnityEditor.Build.NamedBuildTarget.WebGL;
        string defines = PlayerSettings.GetScriptingDefineSymbols(target);
        bool ok;
        try
        {
            PlayerSettings.SetScriptingDefineSymbols(target, string.Join(";",
                System.Array.FindAll(defines.Split(';'), d => d.Trim() != CrazyGamesDefine)));
            ok = BuildTo(LocalTestOutputPath);
        }
        finally
        {
            PlayerSettings.SetScriptingDefineSymbols(target, defines);
        }
        if (!ok) EditorApplication.Exit(1);
    }

    private static bool BuildTo(string outputPath)
    {
        // Applies decompressionFallback + the custom template — same settings Setup All
        // sets, called directly here since batchmode has no one to click through the
        // interactive Setup All confirmation dialog.
        TintedShowdownSetup.SetupWebGLPlayerSettings();

        var scenes = new string[EditorBuildSettings.scenes.Length];
        for (int i = 0; i < scenes.Length; i++)
            scenes[i] = EditorBuildSettings.scenes[i].path;

        BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = outputPath,
            target = BuildTarget.WebGL,
            options = BuildOptions.None
        });

        if (report.summary.result != BuildResult.Succeeded)
        {
            Debug.LogError($"[WebGLBuild] Build {report.summary.result} — {report.summary.totalErrors} error(es). Ver el log completo arriba.");
            return false;
        }

        Debug.Log($"[WebGLBuild] OK — {report.summary.totalSize / (1024 * 1024)} MB en {report.summary.totalTime}. Salida: {outputPath}");
        return true;
    }

    // Written to a temp file first so a failed zip never leaves a half-written one to upload.
    // Entry paths use '/' (portals reject backslash paths).
    private static void ZipFolder(string folder, string zipPath)
    {
        string tmp = zipPath + ".tmp";
        if (File.Exists(tmp)) File.Delete(tmp);
        using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
        {
            foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
            {
                string entry = Path.GetRelativePath(folder, file).Replace('\\', '/');
                if (entry.StartsWith(".git/")) continue;
                zip.CreateEntryFromFile(file, entry, System.IO.Compression.CompressionLevel.Optimal);
            }
        }
        if (File.Exists(zipPath)) File.Delete(zipPath);
        File.Move(tmp, zipPath);
    }
}
