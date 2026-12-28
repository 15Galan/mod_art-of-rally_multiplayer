# Cómo contribuir

Gracias por echar una mano. Este documento recoge cómo se trabaja en el repositorio: ramas,
commits, cómo probar los cambios en el juego y cómo está organizado el código.

## Flujo de trabajo (GitFlow)

- `master`: versiones publicadas.
  - Cada versión lleva su etiqueta `vX.Y.Z`.
  - Y su `.zip` en las
    [versiones de GitHub](https://github.com/15Galan/mod_art-of-rally_multiplayer/releases).
- `dev`: integración del trabajo terminado y probado.
- `feat/<funcionalidad>` y `fix/<problema>`: salen de `dev` y vuelven a `dev`.
  - También `chore/`, `docs/`, `build/` o `refactor/` cuando no es ni lo uno ni lo otro.

Nada se sube directamente a `dev` ni a `master`:

- todo entra por *pull request* contra `dev`;
- con la revisión y aprobación de otra persona;
- y se une con un commit de *merge* (sin *squash* ni *rebase*), para que se vea qué commits trajo
  cada rama.

De `dev` a `master` solo se pasa al publicar una versión.

Una rama de un solo commit está bien si el cambio es trivial; si no, se divide en commits
atómicos (un cambio lógico por commit, y que cada uno compile). Antes de abrir la *pull
request*, la rama se prueba en el juego.

## Commits

- [Conventional Commits](https://www.conventionalcommits.org/es/v1.0.0/), en español:
  `feat(espectador): …`, `fix(sala): …`, `docs: …`.
- El cuerpo explica el porqué, no solo el qué.
- Sin líneas `Co-Authored-By`.

## Idioma

- Nombres de ficheros, código y mensajes del registro (`Plugin.Log`): en inglés.
- Comentarios: en español.
- Textos que ven los jugadores (interfaz, instaladores, `package/README.txt`): en español.
  - Los botones, títulos y etiquetas van en minúsculas, como los del juego.

## Versiones

- [Versionado semántico](https://semver.org/lang/es/). La versión está solo en `<Version>` de
  `ArtOfRallyMultiplayer.csproj`; el código la recibe al compilar (`Plugin.Version`).
- **La sube la rama que trae los cambios**, en su propio commit (`chore: versión X.Y.Z`), si la
  versión de `dev` ya está publicada:
  - `fix/…`: sube el último número (`1.2.0` → `1.2.1`);
  - `feat/…`: sube el del medio (`1.2.0` → `1.3.0`);
  - si `dev` ya tiene una versión sin publicar, solo se sube si el cambio es de un nivel mayor
    (una `feat/` sobre una `1.2.1` sin publicar la deja en `1.3.0`).
- La versión llega igual a `dev` y a `master`; al publicar, la etiqueta `vX.Y.Z` marca el commit
  de `master`.
- `Plugin.ProtocolVersion` es la versión de los mensajes de red:
  - **se sube siempre** que cambia un mensaje (`src/Protocol.cs`, `Packet.Build` y su lectura);
  - jugadores con distinta versión de protocolo no pueden estar en la misma sala.

Para publicar una versión:

1. Une `dev` a `master` (`git merge --no-ff dev`).
2. Etiqueta ese commit con la versión de `<Version>`: `git tag -a vX.Y.Z`.
3. Genera el `.zip` con `./build-package.sh` y publícalo en una versión de GitHub con esa
   etiqueta.

## Compilar y probar

Hace falta el juego instalado (el proyecto enlaza sus DLL, que no están en el repositorio) con
BepInEx 5 y el SDK de .NET 8.

```sh
# Con Nix (Linux)
nix develop path:. -c dotnet build -c Release -p:Install=true

# Sin Nix (Windows u otra ruta del juego)
dotnet build -c Release -p:Install=true -p:GameDir="C:\Program Files (x86)\Steam\steamapps\common\artofrally"
```

`-p:Install=true` copia la DLL a `BepInEx/plugins/Multiplayer` del juego. La compilación no
debe dar avisos. Con el juego abierto, hay que reiniciarlo para cargar la DLL nueva.

- **Pilotos de prueba**, para probar sin amigos:
  - pon `TestDrivers = true` en la sección `[Testing]` de
    `BepInEx/config/es.srgalan.artofrally.multiplayer.cfg`;
  - el anfitrión puede añadir pilotos simulados en la sala;
  - solo existen en su juego.
- **Registros**:
  - el del mod: `<juego>/BepInEx/LogOutput.log`;
  - el de Unity en Linux: `~/.config/unity3d/Funselektor Labs/art of rally/Player.log`;
  - el de Unity en Windows:
    `%USERPROFILE%\AppData\LocalLow\Funselektor Labs\art of rally\Player.log`.
- **Choques**: el registro apunta cada golpe con el tiempo de carrera, dónde estaba el otro coche y
  las velocidades. Con los registros de dos jugadores se busca el mismo choque por ese tiempo.
- **Actualización automática**: compila con `-p:Version=1.0.9` (o cualquier versión anterior
  a la última publicada) para que el mod la ofrezca al arrancar.
- Todo se tiene que poder manejar con teclado y mando: el mod no usa el ratón.

Para generar el `.zip` de los jugadores: `./build-package.sh` (Linux con Nix). Descarga
BepInEx 5.4.23.6, comprueba su firma y deja `dist/art_of_rally_Mod-Multiplayer-vX.Y.Z.zip`.

## Investigar el juego

El código del juego no se publica: ni sus DLL ni el código descompilado entran en el
repositorio. Para consultarlo, descompílalo en `decompiled/` (ignorada por git):

```sh
nix shell nixpkgs#ilspycmd -c ilspycmd -p -o decompiled \
  ~/.local/share/Steam/steamapps/common/artofrally/artofrally_Data/Managed/Assembly-CSharp.dll
```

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
| `src/CarHits.cs`, `src/Mp.Hits.cs`                                                              | Choques: tu coche se queda con su parte del golpe, según las masas, y envía la suya al otro (mensaje `Hit`)                                       |
| `src/StageTrack.cs`                                                                             | Progreso en el tramo con los waypoints del juego                                                                                                  |
| `src/Patches.cs`                                                                                | Parches Harmony                                                                                                                                   |

Flujo de una carrera:

1. **Condiciones**: el anfitrión las elige y, al confirmarlas:
   - se sortea lo aleatorio;
   - se envía el plan: área, escena, sentido, clima, categoría y orden de parrilla.
2. **Garaje**: todos pasan al garaje, que rellena los datos de la contrarreloj.
   `RallyManager.LoadFirstStage` vuelve a forzar el tramo del plan.
3. **Parrilla**: al acabar la introducción, `PanelManager.AddPanelClearHistory` abre la parrilla
   del mod en lugar de la pantalla previa del juego.
   - `EventManager.DoCarPositioning` coloca a cada uno en su casilla: 2 columnas intercaladas
     desde el punto de salida hacia atrás, por la línea central de la carretera (waypoints del
     juego), a menos de 20 m de la puerta de salida.
4. **Salida**: con la señal del anfitrión se entra en la espera de salida del juego.
   - `PreStageScreen.TransitionToRacing` espera a la hora acordada, compensada con la mitad del
     ping.
5. **Clasificación**:
   - los que llegan, por el tiempo del cronómetro del juego;
   - el resto, por su progreso en el tramo.

## Hoja de ruta

Estado de cada tarea:

- 🔴 pendiente;
- 🟡 en prueba: hecha, a falta de probarla en el juego;
- 🟢 completada: unida a `dev`.

El estado se actualiza en esta lista dentro de la propia rama, antes de unirla.

- `fix/cursor-raton`
  - 🟢 El cursor del ratón no se ve en la ventana de sala.
- `fix/textos-estado`
  - 🟢 Los textos de estado de pilotos y amigos se cortan.
- `fix/personalizacion-coches`
  - 🟢 Los coches remotos salen con la librea por defecto, no la elegida.
- `feat/pilotos-de-prueba`
  - 🟢 Pilotos simulados para probar sin amigos (`[Testing] TestDrivers`).
- `fix/posicion-hud`
  - 🟢 El panel de carrera tapa la interfaz del juego: llevarlo al borde derecho, centrado.

### Modo multijugador propio

En lugar de sincronizar el menú de contrarreloj, el modo tiene pantallas propias hechas con piezas
del juego (fuente, paneles, botones, selectores). Por dentro el tramo se sigue cargando con los datos
de la contrarreloj, rellenados por el mod, sin tocar la configuración guardada del jugador.

- `feat/kit-interfaz`
  - 🟢 Piezas de interfaz (uGUI) clonadas del juego, con navegación por teclado y mando.
- `feat/pantalla-sala`
  - 🟢 Sala solo para amigos: pilotos, amigos, salas de los amigos, invitaciones y expulsiones.
- `feat/pantalla-condiciones`
  - 🟢 El anfitrión elige país, tramo, sentido, clima, categoría y colisiones (con «aleatorio»).
  - 🟢 Los demás lo ven en directo.
- `feat/pantalla-garaje`
  - 🟢 Cada piloto elige coche y librea y marca «listo».
  - 🟢 El primero en marcarlo pone en marcha 30 s de cuenta atrás.
- `feat/parrilla-salida`
  - 🟢 Parrilla tras la introducción, con salida automática.
  - 🟢 Abandonar desde la pausa.
  - 🟢 Sin fantasmas ni clasificaciones online.
- `feat/pausa-multijugador`
  - 🟢 La pausa no detiene la carrera.
  - 🟢 Sin reiniciar ni modo foto.
  - 🟢 «abandonar y salir» vuelve a la sala.
- `feat/pantalla-resultados`
  - 🟢 Cierre 60 s después del primero en meta.
  - 🟢 Clasificación en directo, «otra carrera» y «volver a la sala».
- `feat/modo-espectador`
  - 🟢 Al terminar, cámaras de la repetición siguiendo en directo a los demás, cambiando de piloto.
- `feat/camara-parrilla`
  - 🟢 En la parrilla, la cámara enfoca al primero de la parrilla en lugar de a tu coche.
- `feat/unirse-en-carrera`
  - 🟢 Quien entra durante una carrera ve en la sala la clasificación en directo y se une a la siguiente.
  - 🔴 Verla en directo como espectador, en lugar de solo la clasificación.
- `feat/menu-un-jugador`
  - 🟢 Los modos del juego pasan a una pantalla «un jugador», separada de «multijugador» en el
    menú principal.
- `feat/actualizacion-automatica`
  - 🟢 Al arrancar, el mod busca una versión nueva en GitHub y ofrece instalarla.
  - 🟢 La descarga se comprueba con su firma SHA-256 y la DLL se cambia al momento en Linux, o al
    cerrar el juego en Windows y Proton.
  - 🟡 Falta probar en Windows y Proton el cambio de la DLL al cerrar el juego.

### Errores conocidos

- `fix/reinicio-rapido`
  - 🟢 El atajo de reinicio rápido (cruceta abajo en el mando) reinicia el tramo solo para quien
    lo pulsa: en contrarreloj, `ShortcutManager` llama a `RestartStage` al momento. Hay que
    bloquearlo en multijugador; recolocar el coche y cambiar una rueda pinchada se mantienen.
- `fix/colisiones`
  - 🔴 Las colisiones no son simétricas: cada uno ve el coche del otro como un objeto cinemático
    (de masa infinita), y el impacto solo mueve a quien lo nota en su juego.
  - 🔴 El coche del anfitrión suele hacer de «tanque»: recibe el golpe, pero es el invitado quien
    sale despedido.
  - 🔴 Chocar por detrás no afecta al coche de delante: es como chocar con una pared que mantiene
    su velocidad.
  - Plan, por pasos que se pueden probar por separado:
    - 🟡 Paso 1: repartir el golpe según la masa de los dos coches (`LocalCarHits`). Tu coche se
      devuelve la parte del golpe que le tocaría al otro (con coches iguales, la mitad).
    - 🟡 Paso 2: enviar al otro su parte del golpe (mensaje nuevo `Hit`, protocolo 8).
      - Si los dos notan el mismo choque, cada uno se queda con su parte local e ignora la que
        le llega.
      - Si llega un golpe antes de notar el choque, el coche del otro se vuelve atravesable un
        momento (`Ghost`).
    - 🔴 Paso 3, si hace falta: mostrar los coches cercanos más cerca de su posición real
      (predicción con su velocidad), para que el choque coincida en los dos juegos.
    - 🔴 Grabar una misma carrera desde los dos lados (vídeos y `LogOutput.log` de cada uno) con
      golpes por detrás, roces laterales y golpes despacio.
- `fix/sonido-final`
  - 🟢 Al terminar la carrera hay un ruido que petardea, como si se solapara la música o sonara
    el coche (como antes los neumáticos).
- `feat/coches-remotos-animados`
  - 🟢 Los coches de los demás no giran las ruedas: son el modelo del garaje, sin sus scripts.
  - 🟢 Tampoco encienden las luces de freno.
- `fix/seleccion-gris`
  - 🟢 A veces, al volver atrás hasta la selección de tramo, todo aparece en gris (desactivado)
    hasta pasar por encima.

### Ideas

Modos de juego, además de la carrera de un tramo que hay ahora:

- **Rally por etapas**: varios tramos seguidos, como el modo carrera del juego.
  - Clasificación por tiempo acumulado.
  - Los daños se arrastran de un tramo a otro, con reparaciones entre tramos.
- **Carrera por equipos**: la clasificación suma los tiempos o los puestos de cada equipo.

Mejoras:

- **Pilotos con fantasmas**: que los pilotos de prueba reproduzcan fantasmas de récords del juego
  (los tuyos o los de las clasificaciones) en lugar de ir por la línea central como en un
  Scalextric.
  - Así conducen como una persona: frenan, derrapan y van a ritmo de récord.
