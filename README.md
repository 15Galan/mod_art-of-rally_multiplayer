# Mod de *art of rally* para añadir multijugador

Plugin de BepInEx 5 que añade carreras **simultáneas** con amigos de Steam (hasta 6).
La misma DLL sirve para Windows, Linux nativo y Proton.

## Generar el paquete del mod para repartir

La versión del mod se obtiene del fichero `ArtOfRallyMultijugador.csproj`.

```sh
./crear-paquete.sh
```

El ZIP lleva `Instalar.bat` (Windows), `instalar-linux.sh`, `LEEME.txt` y BepInEx 5.4.23.6
ya descomprimido. Las instrucciones para los jugadores están en `paquete/LEEME.txt`.

Para compilar e instalar solo en tu juego: `nix develop path:. -c dotnet build -c Release -p:Install=true`.

## Cómo funciona

| Archivo                                                                                         | Pieza del mod                                                                                                                                     |
| ----------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------- |
| `src/Mp.Net.cs`                                                                                 | Sala de Steam solo para amigos (máx. 6), salas de los amigos, invitaciones, expulsar, P2P                                                         |
| `src/Mp.Menu.cs`                                                                                | Botón «multijugador» (clon del de contrarreloj) en el menú principal                                                                              |
| `src/Ui/`                                                                                       | Kit de interfaz: piezas clonadas del menú del juego (botón, selector, filas, listas, pantallas)                                                   |
| `src/Mp.Lobby.cs`                                                                               | Pantallas de entrada (crear sala o entrar en la de un amigo) y de sala                                                                            |
| `src/Mp.ConditionsScreen.cs`, `src/Mp.Conditions.cs`, `src/Conditions.cs`                       | Pantalla de condiciones (con «aleatorio»), sincronización y sorteo                                                                                |
| `src/Mp.GarageScreen.cs`, `src/Mp.Garage.cs`, `src/Mp.GarageLineup.cs`, `src/Ui/KitCarSpecs.cs` | Garaje: coche, librea y datos del coche, escena 3D con los coches de todos, «listo» y cuenta atrás de 30 s                                        |
| `src/Mp.GridScreen.cs`, `src/Mp.GridCamera.cs`                                                  | Parrilla: en lugar de la previa del tramo, tras la introducción; salida automática (5 s / máx. 30 s) (la cámara enfoca al primero de la parrilla) |
| `src/Mp.RaceEnd.cs`, `src/Mp.ResultsScreen.cs`                                                  | Cierre de la carrera (60 s desde el primero en meta) y resultados en lugar del fin de tramo, con «otra carrera» y «volver a la sala»              |
| `src/Mp.Pause.cs`                                                                               | Menú de pausa: no detiene la carrera; «abandonar y espectar» y «abandonar y salir» en lugar de reiniciar, salir y modo foto                       |
| `src/Mp.Spectator.cs`                                                                           | Modo espectador: cámaras de la repetición (automática o helicóptero) siguiendo a quien sigue en el tramo                                          |
| `src/Mp.LiveRace.cs`                                                                            | Carrera en marcha vista desde la sala (al entrar tarde o volver antes): clasificación en directo; se entra en la siguiente                        |
| `src/Mp.Gui.cs`                                                                                 | Avisos y HUD de carrera (IMGUI con la fuente del juego)                                                                                           |
| `src/Mp.cs`                                                                                     | Plan de carrera, salida sincronizada, clasificación, casillas de parrilla a lo largo de la carretera                                              |
| `src/RemoteCar.cs`, `src/Mp.Remote.cs`                                                          | Coches remotos: prefab real + librea, sin scripts, Rigidbody cinemático interpolado                                                               |
| `src/StageTrack.cs`                                                                             | Progreso en el tramo con los waypoints del juego                                                                                                  |
| `src/Patches.cs`                                                                                | Parches Harmony                                                                                                                                   |

Flujo: el anfitrión elige las condiciones y, al confirmarlas, se sortea lo aleatorio y se envía el
plan (área, escena, sentido, clima, categoría, orden de parrilla); todos pasan al garaje, que
rellena los datos de la contrarreloj. `RallyManager.LoadFirstStage` vuelve a forzar el tramo del plan.
En el tramo, al acabar la introducción `PanelManager.AddPanelClearHistory` abre la parrilla del
mod en lugar de la pantalla previa; con la señal del anfitrión se entra en la espera de salida del juego y
`PreStageScreen.TransitionToRacing` espera a la hora acordada (compensada con la mitad del ping). `EventManager.DoCarPositioning` coloca a
cada uno en su casilla: 2 columnas intercaladas desde el punto de salida hacia atrás, por la línea
central de la carretera (waypoints del juego), a menos de 20 m de la puerta de salida.

Clasificación: los que llegan, por tiempo del cronómetro del juego; el resto, por progreso.

## Desarrollo (GitFlow)

- `master`: versiones publicadas (lo que se reparte en el ZIP).
- `dev`: integración del trabajo en curso; puede no estar terminado.
- `feat/<funcionalidad>` y `fix/<funcionalidad>`: salen de `dev` y vuelven a `dev`.
- Mensajes de commit con [Conventional Commits](https://www.conventionalcommits.org/es/v1.0.0/).

### Hoja de ruta
| Rama | Estado | Qué resuelve |
|---|---|---|
| `fix/cursor-raton` | unida | El cursor del ratón no se ve en la ventana de sala. |
| `fix/textos-estado` | unida | Los textos de estado de pilotos y amigos se cortan. |
| `fix/personalizacion-coches` | unida | Los coches remotos salen con la librea por defecto, no la elegida. |
| `feat/pilotos-de-prueba` | unida | Pilotos simulados para probar sin amigos (`[Pruebas] PilotosDePrueba`). |
| `fix/posicion-hud` | unida | El panel de carrera tapa la interfaz del juego: llevarlo al borde derecho, centrado. |

#### Modo multijugador propio

En lugar de sincronizar el menú de contrarreloj, el modo tiene pantallas propias hechas con piezas
del juego (fuente, paneles, botones, selectores). Por dentro el tramo se sigue cargando con los datos
de la contrarreloj, rellenados por el mod, sin tocar la configuración guardada del jugador.

| Rama | Estado | Qué resuelve |
|---|---|---|
| `feat/kit-interfaz` | unida | Piezas de interfaz (uGUI) clonadas del juego, con navegación por teclado y mando. |
| `feat/pantalla-sala` | unida | Sala solo para amigos: pilotos, amigos, salas de los amigos, invitaciones y expulsiones. |
| `feat/pantalla-condiciones` | unida | El anfitrión elige país, tramo, sentido, clima, categoría y colisiones (con «aleatorio»); los demás lo ven en directo. |
| `feat/pantalla-garaje` | unida | Cada piloto elige coche y librea y marca «listo»; el primero pone en marcha 30 s de cuenta atrás. |
| `feat/parrilla-salida` | unida | Parrilla tras la introducción con salida automática, abandonar en la pausa, sin fantasmas ni clasificaciones online. |
| `feat/pausa-multijugador` | unida | La pausa no detiene la carrera; sin reiniciar ni modo foto; «abandonar y salir» a la sala. |
| `feat/pantalla-resultados` | unida | Cierre 60 s después del primero en meta; clasificación en directo, «otra carrera» y «volver a la sala». |
| `feat/modo-espectador` | unida | Al terminar, cámaras de la repetición siguiendo en directo a los demás, cambiando de piloto. |
| `feat/camara-parrilla` | unida | En la parrilla, la cámara enfoca al primero de la parrilla en lugar de a tu coche. |
| `feat/unirse-en-carrera` | unida (v1.0.0); sigue: verla en directo | Quien entra durante una carrera ve en la sala la clasificación en directo y se une a la siguiente. Pendiente: verla en directo como espectador. |

#### Ideas para más adelante

- Aceptar tramos de la comunidad (`CUSTOM`) si todos los de la sala tienen el mismo.
- Mod aparte de «coches y tramos adicionales»: coches nuevos sobre la física de uno existente,
  zonas de salto que recolocan pasada la rampa y edificios que se vuelven transparentes.
