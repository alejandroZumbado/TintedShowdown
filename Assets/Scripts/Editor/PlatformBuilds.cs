using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Builds de Windows y Android, desde el menú o sin abrir Unity:
//   Unity.exe -batchmode -quit -projectPath <repo> -buildTarget Win64   -executeMethod PlatformBuilds.BuildWindows
//   Unity.exe -batchmode -quit -projectPath <repo> -buildTarget Android -executeMethod PlatformBuilds.BuildAndroid
//   Unity.exe -batchmode -quit -projectPath <repo> -buildTarget Android -executeMethod PlatformBuilds.BuildAndroidPlayStore
//   Unity.exe -batchmode -quit -projectPath <repo> -buildTarget Android -executeMethod PlatformBuilds.BuildAndroidAdTest
// En batchmode sale con código 1 si falla. Salida en E:\Users\Alejandro\Opal\Builds\
// (misma convención que WebGLBuildScript y que Cannons).
public static class PlatformBuilds
{
    private const string BuildsRoot = @"E:\Users\Alejandro\Opal\Builds";
    private static string WindowsExe => Path.Combine(BuildsRoot, "Tinted Showdown Windows", "Tinted Showdown.exe");
    private static string AndroidApk => Path.Combine(BuildsRoot, "Tinted Showdown Android", "TintedShowdown.apk");
    private static string AndroidAab => Path.Combine(BuildsRoot, "Tinted Showdown Android", "TintedShowdown.aab");
    private static string AndroidAdTestApk => Path.Combine(BuildsRoot, "Tinted Showdown Android", "TintedShowdown_adtest.apk");

    // Scripting define of the ad test APK (see AdsTestMode). Passed per build, never saved
    // in ProjectSettings, so it can't leak into a Play build.
    private const string AdsTestDefine = "TS_ADS_TEST";

    // Upload key de Play Store. Vive FUERA del repo a propósito: si se filtra o se pierde
    // hay que pedirle a Google un reset de upload key. Hacer backup (USB/nube privada).
    // Las contraseñas NUNCA van en código ni en ProjectSettings: se leen de variables de
    // entorno que Alejandro define en su terminal antes del build.
    private const string DefaultKeystorePath = @"E:\Users\Alejandro\Opal\Keys\tintedshowdown-upload.keystore";
    private const string DefaultKeyAlias = "upload";
    private const string EnvKeystorePath = "TS_KEYSTORE_PATH";
    private const string EnvKeystorePass = "TS_KEYSTORE_PASS";
    private const string EnvKeyAlias = "TS_KEY_ALIAS";
    private const string EnvKeyAliasPass = "TS_KEY_ALIAS_PASS"; // opcional: si falta, usa TS_KEYSTORE_PASS

    // Google Play exige API 36 (Android 16) para apps nuevas y updates desde 2026-08-31.
    // Subirlo cuando Play anuncie el siguiente (se espera API 37 en 2027).
    private const int RequiredTargetSdk = 36;

    [MenuItem("Tinted Showdown/Build Windows")]
    public static void BuildWindows() => Finish(Build(BuildTarget.StandaloneWindows64, WindowsExe));

    // APK firmado con la llave debug de Unity: para instalar y probar, NO para
    // Play Store (eso es BuildAndroidPlayStore).
    [MenuItem("Tinted Showdown/Build Android APK (debug)")]
    public static void BuildAndroid()
    {
        EditorUserBuildSettings.buildAppBundle = false; // .apk, no .aab
        PlayerSettings.Android.useCustomKeystore = false;
        Finish(Build(BuildTarget.Android, AndroidApk));
    }

    /// <summary>
    /// APK de PRUEBA DE ANUNCIOS (llave debug, Development Build): sin tope de frecuencia,
    /// logs de adapters y botón "Test anuncios" (LevelPlay Test Suite). Archivo aparte para
    /// no confundirlo con el APK normal. Nunca subir a Play.
    /// </summary>
    [MenuItem("Tinted Showdown/Build Android APK (prueba de anuncios)")]
    public static void BuildAndroidAdTest()
    {
        EditorUserBuildSettings.buildAppBundle = false;
        PlayerSettings.Android.useCustomKeystore = false;
        Finish(Build(BuildTarget.Android, AndroidAdTestApk, BuildOptions.Development, AdsTestDefine));
    }

    /// <summary>
    /// .aab firmado con la upload key, listo para subir a Play Console.
    /// Sube versionCode en 1 en cada llamada (Play rechaza un código repetido; los saltos
    /// por builds fallidos no importan). Falla explícitamente si falta keystore o contraseña,
    /// en vez de caer a la llave debug (Play rechazaría ese .aab).
    /// </summary>
    [MenuItem("Tinted Showdown/Build Android AAB (Play Store)")]
    public static void BuildAndroidPlayStore()
    {
        if (!TryConfigureUploadKey(out string error))
        {
            Debug.LogError($"[Build Android AAB] {error}");
            Finish(false);
            return;
        }

        bool ok = false;
        try
        {
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)RequiredTargetSdk;
            PlayerSettings.Android.bundleVersionCode++;
            AssetDatabase.SaveAssets(); // persiste versionCode en ProjectSettings (commitear)
            Debug.Log($"[Build Android AAB] version {PlayerSettings.bundleVersion} (code {PlayerSettings.Android.bundleVersionCode}), targetSdk {RequiredTargetSdk}");

            EditorUserBuildSettings.buildAppBundle = true;
            ok = Build(BuildTarget.Android, AndroidAab);
        }
        finally
        {
            // No dejar ruta/alias guardados en ProjectSettings (se commitea); las
            // contraseñas Unity no las serializa nunca, pero igual se limpian.
            PlayerSettings.Android.useCustomKeystore = false;
            PlayerSettings.Android.keystorePass = string.Empty;
            PlayerSettings.Android.keyaliasPass = string.Empty;
            EditorUserBuildSettings.buildAppBundle = false;
            AssetDatabase.SaveAssets();
        }
        // Fuera del try: EditorApplication.Exit corta el proceso y el finally no correría.
        Finish(ok);
    }

    static bool TryConfigureUploadKey(out string error)
    {
        string path = Environment.GetEnvironmentVariable(EnvKeystorePath);
        if (string.IsNullOrEmpty(path)) path = DefaultKeystorePath;
        string storePass = Environment.GetEnvironmentVariable(EnvKeystorePass);
        string alias = Environment.GetEnvironmentVariable(EnvKeyAlias);
        if (string.IsNullOrEmpty(alias)) alias = DefaultKeyAlias;
        string aliasPass = Environment.GetEnvironmentVariable(EnvKeyAliasPass);
        if (string.IsNullOrEmpty(aliasPass)) aliasPass = storePass;

        if (!File.Exists(path))
        {
            error = $"Keystore no encontrado en '{path}'. Crearlo con keytool (ver docs/PLAY_STORE.md) o definir {EnvKeystorePath}.";
            return false;
        }
        if (string.IsNullOrEmpty(storePass))
        {
            error = $"Falta la variable de entorno {EnvKeystorePass} (contraseña del keystore).";
            return false;
        }

        PlayerSettings.Android.useCustomKeystore = true;
        PlayerSettings.Android.keystoreName = path;
        PlayerSettings.Android.keystorePass = storePass;
        PlayerSettings.Android.keyaliasName = alias;
        PlayerSettings.Android.keyaliasPass = aliasPass;
        error = null;
        return true;
    }

    static bool Build(BuildTarget target, string outputPath,
                      BuildOptions options = BuildOptions.None, params string[] extraDefines)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
        string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();

        BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = outputPath,
            target = target,
            options = options,
            extraScriptingDefines = extraDefines
        });

        if (report.summary.result != BuildResult.Succeeded)
        {
            Debug.LogError($"[Build {target}] {report.summary.result} — {report.summary.totalErrors} error(es). Ver log arriba.");
            return false;
        }
        Debug.Log($"[Build {target}] OK — {report.summary.totalSize / (1024 * 1024)} MB en {report.summary.totalTime}. Salida: {outputPath}");
        return true;
    }

    // en batchmode el resultado va al código de salida; en el Editor solo al log
    static void Finish(bool ok)
    {
        if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
    }
}
