# Play Store — checklist de publicación (Tinted Showdown)

Revisado 2026-12-16. ✅ hecho · ❌ falta · ❓ sin verificar / decisión pendiente.
Detalle de build y firma: `docs/PLAY_STORE.md`. Respuestas Data safety: `docs/DATA_SAFETY.md`.

## Ficha
- ✅ Icono 512 — elegido variante G (mira neón 4 colores, fondo tinta) 2026-12-16: `docs/store/graphics/icon_512.png` + `adaptive_bg/fg_432.png`. En proyecto: `Assets/UI/AppIcon/` asignado por `AppIconSetup` (menú *Tinted Showdown → Apply App Icon*). Variantes A–G y `make_icon.py` en `docs/store/graphics/`.
- ❌ Feature graphic 1024×500 — no existe.
- ❌ ≥2 capturas de teléfono — no hay capturas en el repo (sacar del Honor: menú, partida, pantalla de ganador).
- ❌ Descripción corta (≤80) y larga — no escritas.

## Políticas
- ✅ Política de privacidad pública — https://alejandrozumbado.github.io/tinted-showdown-build/privacy.html (HTTP 200).
- ✅ Data safety — respuestas listas en `docs/DATA_SAFETY.md`; falta solo copiarlas a Play Console al crear la app.
- ❌ Clasificación IARC — cuestionario en Play Console, no hecho.
- ❓ Público objetivo — hay anuncios: no marcar menores de 13 sin revisar Families policy.

## Build y firma
- ✅ Package definitivo — `com.drixwave.tintedshowdown` (`ProjectSettings.asset`). Permanente tras la 1ª subida.
- ❌ Upload keystore + backup — `E:\Users\Alejandro\Opal\Keys` no existe; comando keytool en `docs/PLAY_STORE.md`.
- ❌ AAB firmado — nunca generado (solo `TintedShowdown.apk` debug en `Builds/Tinted Showdown Android`). Script listo: `PlatformBuilds.BuildAndroidPlayStore`.
- ✅ Target SDK 36 — `AndroidTargetSdkVersion: 36`, min 25, ARM64.
- ✅ versionCode — `AndroidBundleVersionCode: 1`, sube solo en cada AAB. ❓ `bundleVersion` es `0.1` (¿1.0.0 para lanzar?).

## Monetización y cuenta
- ❓ Anuncios — LevelPlay + Unity Ads integrados y conectados (Game ID 800525277); anuncio en teléfono SIN probar. Al publicar: app LevelPlay "Temp" → live.
- ❌ IAP "Quitar anuncios" — `NoAdsEntitlement.cs` existe pero sin paquete de compras ni producto en Play (F2.3); precio sin decidir. No bloquea lanzar sin IAP.
- ❓ Cuenta Play Console — sin crear / tipo (personal u organización) sin decidir.
- ❌ Prueba cerrada — si la cuenta es personal: 12 testers × 14 días antes de producción.

## Qué tan cerca
Código casi listo (SDK, package, privacidad, Data safety). Falta lo de fuera del código: gráficos/textos de ficha, keystore + AAB, cuenta Play, IARC, prueba de anuncios y prueba cerrada (~2-3 semanas por los 14 días).
