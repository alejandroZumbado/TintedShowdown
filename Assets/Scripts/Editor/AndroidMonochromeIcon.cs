using System.IO;
using System.Text.RegularExpressions;
using UnityEditor.Android;
using UnityEngine;

/// <summary>
/// Icono temático (monocromo) de Android 13+ (2026-12-23, ficha Play de Alejandro; copiado de Cannons f543d26).
/// Why: Unity 6.3 no tiene capa "monochrome" en Player Settings; sin ella, con iconos temáticos activos
/// el launcher muestra el icono a color o uno genérico. Tras generar el proyecto Gradle:
///  1. copia ArtSource/icon_adaptive/monochrome/mipmap-*/ic_launcher_monochrome.png al módulo launcher
///     con el nombre del frente que Unity usó + "_monochrome";
///  2. añade &lt;monochrome&gt; a cada XML de mipmap-anydpi-v26 que tenga &lt;foreground&gt;.
/// Los PNG viven fuera de Assets a propósito: no se importan ni viajan en otros builds.
/// Falla el build (excepción) si falta un PNG: mejor que salir sin icono temático en silencio.
/// </summary>
public class AndroidMonochromeIcon : IPostGenerateGradleAndroidProject
{
    const string SourceDir = "ArtSource/icon_adaptive/monochrome";
    const string SourceFile = "ic_launcher_monochrome.png";
    static readonly string[] Densities = { "mdpi", "hdpi", "xhdpi", "xxhdpi", "xxxhdpi" };
    static readonly Regex Foreground = new Regex("<foreground[^>]*@mipmap/([A-Za-z0-9_]+)");

    public int callbackOrder => 100;

    public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
    {
        // Unity pasa la ruta de unityLibrary; los iconos los genera en el módulo launcher, al lado.
        string res = Path.Combine(Path.GetDirectoryName(unityLibraryPath), "launcher", "src", "main", "res");
        string anydpi = Path.Combine(res, "mipmap-anydpi-v26");
        if (!Directory.Exists(anydpi))
        {
            Debug.LogWarning("[AndroidMonochromeIcon] Sin mipmap-anydpi-v26: ¿falta el icono adaptable? (ver AppIconSetup)");
            return;
        }

        foreach (string xmlPath in Directory.GetFiles(anydpi, "*.xml"))
        {
            string xml = File.ReadAllText(xmlPath);
            var m = Foreground.Match(xml);
            if (!m.Success || xml.Contains("<monochrome")) continue;

            string monoName = m.Groups[1].Value + "_monochrome";
            CopyMonochrome(res, monoName);
            xml = xml.Replace("</adaptive-icon>",
                "  <monochrome android:drawable=\"@mipmap/" + monoName + "\" />\n</adaptive-icon>");
            File.WriteAllText(xmlPath, xml);
            Debug.Log("[AndroidMonochromeIcon] Monocromo añadido a " + Path.GetFileName(xmlPath));
        }
    }

    static void CopyMonochrome(string res, string monoName)
    {
        foreach (string d in Densities)
        {
            string src = Path.Combine(SourceDir, "mipmap-" + d, SourceFile);
            if (!File.Exists(src))
                throw new FileNotFoundException("Falta el icono monocromo", src);
            string dstDir = Path.Combine(res, "mipmap-" + d);
            Directory.CreateDirectory(dstDir);
            File.Copy(src, Path.Combine(dstDir, monoName + ".png"), true);
        }
    }
}
