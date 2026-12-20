# Data safety (Play Console) — Tinted Showdown Android

Respuestas listas para copiar en Play Console → Política de la app → **Seguridad de los datos**.
Armado 2026-12-05 cruzando el código (SDKs reales del APK) con las tablas oficiales de Unity
para cada SDK (fuentes al final). Regla de Google: se declara lo que recoge la app **y** cada SDK.

Por qué es la UNIÓN de las tablas: Google exige declarar todo lo que cualquier SDK incluido
recoge, aunque un dato solo lo use uno. Ante la duda se declara (declarar de más no penaliza;
declarar de menos sí puede bajar la app).

**Mantener al día:** si se agrega IAP real, analytics, otra red (AdMob) o cambia el público,
revisar esta tabla **y** `Assets/WebGLTemplates/TintedShowdown/privacy.html` (deben coincidir).

## SDKs que cuentan (Android)

| SDK | Para qué | Tabla oficial |
|---|---|---|
| Unity Authentication (UGS) | ID anónimo, requerido por Relay | Authentication |
| Unity Relay (services.multiplayer) | Conexión de partidas, también solo vs bots | MPS SDK / Relay |
| Unity Lobby (services.multiplayer) | Lista de salas públicas (desde 2026-12-19) | MPS SDK / Lobby |
| LevelPlay 9.7.0 | Mediación de anuncios | LevelPlay |
| Unity Ads (adapter dentro de LevelPlay) | Red de anuncios | Unity Ads |

No cuentan: PlayerPrefs (nombre, estadísticas, respuesta de consentimiento, última vez que vio
un anuncio) — **nunca salen del teléfono**, y Google no considera "recogido" lo que se queda en
el dispositivo. Excepción: el nombre sí sale al jugar online (ver "Nombre"). Matchmaker no se usa.

## 1. Preguntas generales

| Pregunta | Respuesta | Por qué |
|---|---|---|
| ¿La app recoge o comparte alguno de los tipos de datos requeridos? | **Sí** | Todos los SDKs de arriba dicen Sí |
| ¿Todos los datos se encriptan en tránsito? | **Sí** | Relay DTLS/WSS, Auth/LevelPlay/Unity Ads HTTPS |
| ¿La app permite crear una cuenta? | **No** | Login anónimo automático, sin usuario/contraseña. Si se responde Sí, Google exige URL web de borrado de cuenta |
| ¿Ofrecen una forma de pedir que se borren los datos? | **Sí** | Por correo, ya dicho en la política de privacidad |
| Revisión de seguridad independiente | No | |
| Público / Familias | No dirigido a menores de 13 | Igual que COPPA "Not directed" en LevelPlay |

## 2. Tipos de datos

Columnas como en el formulario: **Recogido / Compartido / Efímero / Obligatorio u opcional / Fines**.
Fines usan los nombres de Play Console: Funcionalidad de la app, Analítica, Publicidad o marketing,
Prevención de fraudes/seguridad/cumplimiento, Gestión de la cuenta.

### Ubicación
- **Ubicación aproximada** — Recogido Sí / Compartido Sí / Efímero No / Obligatorio /
  Funcionalidad, Analítica, Publicidad, Prevención de fraudes.
  (IP → ubicación aproximada: Relay, LevelPlay, Unity Ads.)
- Ubicación precisa — **No**.

### Información personal
- **Nombre** — Recogido Sí / Compartido No / Efímero **No** / Obligatorio / Funcionalidad.
  Cambió de Efímero Sí a No el 2026-12-19: al crear una sala pública el apodo queda en Unity Lobby
  mientras la sala está abierta y lo ve cualquier jugador. Unity no dice cuánto lo retiene después,
  así que se declara lo más prudente.
  Juicio propio (no está en tablas de Unity): el apodo viaja por Relay a los jugadores de la
  partida y no se guarda en ningún servidor nuestro. Compartir con otros jugadores por acción del propio
  usuario no cuenta como "compartido" para Google.
- **ID de usuario** — Recogido Sí / Compartido Sí / Efímero No / Obligatorio /
  Funcionalidad, Gestión de la cuenta. (ID anónimo de Unity Authentication; Unity Ads también.)
- Correo, dirección, teléfono, etc. — **No**.

### Información financiera
- **Historial de compras** — Recogido Sí / Compartido Sí / Efímero No / Obligatorio /
  Publicidad, Analítica. (Lo declara la tabla de Unity Ads aunque hoy no haya IAP; se deja por
  precaución. Ver pregunta abierta.)

### Actividad en la app
- **Interacciones con la app** (vistas y toques, solo dentro del anuncio) — Recogido Sí /
  Compartido Sí / Efímero No / Obligatorio / Publicidad, Analítica, Prevención de fraudes.
- **Otras acciones** (interacción con anuncios, tiempos de uso, actividad de Relay) — Recogido Sí /
  Compartido Sí / Efímero No / Obligatorio / Funcionalidad, Analítica, Publicidad, Prevención de fraudes.

### Información y rendimiento de la app
- **Diagnósticos** — Recogido Sí / Compartido Sí / Efímero No / Obligatorio /
  Funcionalidad, Analítica, Prevención de fraudes.
- **Otros datos de rendimiento** — Recogido Sí / Compartido No / Efímero No / Obligatorio /
  Funcionalidad, Analítica. (Relay.)
- Registros de fallos — **No** (solo Matchmaker, que no se usa).

### Dispositivo u otros IDs
- **Dispositivo u otros IDs** (ID de publicidad, IDs de Unity) — Recogido Sí / Compartido Sí /
  Efímero No / Obligatorio / Funcionalidad, Analítica, Publicidad, Prevención de fraudes.

### Todo lo demás
Mensajes, fotos/videos, audio, archivos, calendario, contactos, salud, navegación web,
búsquedas, apps instaladas: **No**.

## 3. Otras declaraciones de Play Console relacionadas
- **Anuncios:** "¿La app contiene anuncios?" → **Sí**.
- **ID de publicidad** (Contenido de la app → ID de publicidad): **Sí, la usa** — fines Publicidad,
  Analítica, Prevención de fraudes. El permiso `AD_ID` ya está en `Assets/Plugins/Android/AndroidManifest.xml`.
- **Política de privacidad:** https://alejandrozumbado.github.io/tinted-showdown-build/privacy.html

- **IARC:** declarar que los usuarios **interactúan en línea** (ven apodos de desconocidos). No hay chat,
  ni fotos, ni ubicación compartida.

## Fuentes (leídas 2026-12-05; volver a mirar si se actualiza un SDK)
- Relay (MPS SDK): https://docs.unity.com/en-us/mps-sdk/privacy/google-data-safety-relay
- Lobby (MPS SDK, leída 2026-12-19): https://docs.unity.com/en-us/mps-sdk/privacy/google-data-safety-mps-sdk
  Declara ubicación aproximada, identificadores personales y diagnósticos: ya cubiertos arriba.
- Authentication: https://docs.unity.com/en-us/authentication/privacy-and-consent/google-data-safety
- LevelPlay: https://docs.unity.com/en-us/grow/levelplay/platform/legal-resources/google-data-safety-questionnaire
- Unity Ads: https://docs.unity.com/en-us/grow/ads/privacy/google-data-safety
