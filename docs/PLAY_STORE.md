# Play Store — build y release Android

## Una sola vez: upload key
La upload key firma cada .aab. Google re-firma con su propia llave (Play App Signing).
Si se pierde, hay que pedirle un reset a Google (tarda días): **hacer backup** (USB + nube privada).
Nunca dentro del repo.

```powershell
New-Item -ItemType Directory -Force "E:\Users\Alejandro\Opal\Keys"
& "E:\versionesUnity\6000.3.29f1\Editor\Data\PlaybackEngines\AndroidPlayer\OpenJDK\bin\keytool.exe" -genkeypair -v -keystore "E:\Users\Alejandro\Opal\Keys\tintedshowdown-upload.keystore" -alias upload -keyalg RSA -keysize 2048 -validity 10000
```
keytool pide la contraseña y los datos (nombre, "Drixwave", país). Guardar la contraseña en un gestor de contraseñas.

## Cada release
1. Subir `bundleVersion` (texto visible, ej. `1.0.1`) en Player Settings si cambió algo para el usuario.
   `versionCode` se sube solo (+1) en cada build AAB y queda en `ProjectSettings.asset`: commitearlo.
2. Definir la contraseña en la terminal (solo vive en esa terminal) y construir:
```powershell
$env:TS_KEYSTORE_PASS = Read-Host "Keystore pass"
& "E:\versionesUnity\6000.3.29f1\Editor\Unity.exe" -batchmode -quit -nographics -projectPath "E:\Users\Alejandro\Opal\Tinted Showdown" -buildTarget Android -executeMethod PlatformBuilds.BuildAndroidPlayStore -logFile build-android.log
```
   Salida: `E:\Users\Alejandro\Opal\Builds\Tinted Showdown Android\TintedShowdown.aab`.
   Opcionales: `TS_KEYSTORE_PATH`, `TS_KEY_ALIAS` (default `upload`), `TS_KEY_ALIAS_PASS` (default = keystore pass).
3. Subir el .aab en Play Console (prueba interna/cerrada → producción).

APK debug para instalar directo en un teléfono: `PlatformBuilds.BuildAndroid` (no sirve para Play).

## Reglas fijadas
- Target SDK 36 (Play lo exige desde 2026-08-31). Subir cuando Play anuncie el siguiente.
- Solo ARM64 + IL2CPP (Play exige 64-bit).
- Package `com.drixwave.tintedshowdown`: permanente tras la primera subida.
- Solo horizontal (landscape izq/der).

## Comportamiento móvil
- Botón atrás: sub-panel → menú; sala de espera/fin de partida → sale de la sala; menú → cierra la app. En partida se ignora (evita salir por accidente).
- Notch: `SafeAreaRoot` se agrega solo a cada Canvas de pantalla y mete la UI dentro de `Screen.safeArea`.
- Sin internet: mensaje "Sin conexión a internet" antes de intentar Relay.

## Pendiente fuera del código (Play Console)
- Cuenta developer, política de privacidad (UGS login anónimo; luego anuncios), Data safety (respuestas listas en `docs/DATA_SAFETY.md`), clasificación IARC, público objetivo, ficha (ícono 512, gráfico 1024×500, capturas).
- Cuenta personal nueva: prueba cerrada con ~12 testers por 14 días antes de producción.
