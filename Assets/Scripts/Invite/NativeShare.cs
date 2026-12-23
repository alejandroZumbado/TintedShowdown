using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>
/// System share sheet and clipboard, per platform:
/// Android = ACTION_SEND chooser; WebGL = navigator.share (falls back to copying);
/// Editor/Windows = copies the text (no share sheet there).
/// </summary>
public static class NativeShare
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern int ShareTextJs(string title, string text, string url);
    [DllImport("__Internal")] private static extern void CopyToClipboard(string text); // ClipboardPlugin.jslib
#endif

    /// <summary>True where a real share sheet exists (else Share only copies).</summary>
    public static bool HasShareSheet =>
        Application.platform == RuntimePlatform.Android || Application.platform == RuntimePlatform.WebGLPlayer;

    /// <summary>
    /// Opens the share sheet with <paramref name="text"/> (which already contains the link).
    /// Returns false when it could only copy the text instead, so the caller can say "copiado".
    /// </summary>
    public static bool Share(string text, string url)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using var intentClass = new AndroidJavaClass("android.content.Intent");
            using var intent = new AndroidJavaObject("android.content.Intent", intentClass.GetStatic<string>("ACTION_SEND"));
            intent.Call<AndroidJavaObject>("setType", "text/plain").Dispose();
            intent.Call<AndroidJavaObject>("putExtra", intentClass.GetStatic<string>("EXTRA_TEXT"), text).Dispose();
            using var chooser = intentClass.CallStatic<AndroidJavaObject>("createChooser", intent, "Invitar a jugar");
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            activity.Call("startActivity", chooser);
            return true;
        }
        catch (System.Exception e)
        {
            // Never leave the button dead: copy instead and let the caller say so.
            Debug.LogError($"[Invite] Android share failed, copying instead: {e.Message}");
            Copy(text);
            return false;
        }
#elif UNITY_WEBGL && !UNITY_EDITOR
        // 1 = share sheet opened; 0 = no Web Share here, the jslib copied the text instead.
        return ShareTextJs("Tinted Showdown", text, url) == 1;
#else
        Copy(text);
        return false;
#endif
    }

    public static void Copy(string text)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        CopyToClipboard(text); // systemCopyBuffer doesn't reach the browser clipboard
#else
        GUIUtility.systemCopyBuffer = text;
#endif
    }
}
