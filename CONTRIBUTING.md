# Cómo contribuir

Gracias por echar una mano. Este documento recoge cómo se trabaja en el repositorio: *issues*,
ramas, commits, cómo probar los cambios en el juego y cómo está organizado el código.

## Flujo de trabajo (GitFlow)

- `master`: versiones publicadas.
  - Cada versión lleva su etiqueta `vX.Y.Z`.
  - Y su `.zip` en las
    [versiones de GitHub](https://github.com/15Galan/mod_art-of-rally_multiplayer/releases).
- `dev`: integración del trabajo terminado y probado.
- `feat/<número>-<funcionalidad>` y `fix/<número>-<problema>`: salen de `dev` y vuelven a `dev`.
  - El número es el de su *issue* (ver [Organización del trabajo](#organización-del-trabajo)).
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
- Sin el número del *issue* en el título: ya está en el nombre de la rama.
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

`path:.` hace falta porque Nix no abre repositorios con objetos SHA-256 como este: sin él,
`nix develop` falla con «unknown object format 'sha256'».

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

## Organización del trabajo

El trabajo se organiza en GitHub, para que cada uno pueda ponerse cuando quiera sin tener que
preguntar al otro:

- [*Issues*](https://github.com/15Galan/mod_art-of-rally_multiplayer/issues): cada error, propuesta
  o tarea, con su conversación.
- [*Milestones*](https://github.com/15Galan/mod_art-of-rally_multiplayer/milestones): en qué
  versión del mod entra cada *issue*.
  - **v1: multijugador completo**: los objetivos actuales del mod y sus modos de juego
    multijugador.
  - **v2: crossplay con Epic Games**: hacer compatible con Epic Games todo lo anterior, cuando
    esté terminado.
- Tablero de *Projects*: el estado de cada *issue*, en su columna «Status».
  - 🔴 **Incompleto**: pendiente.
  - 🟡 **Completando**: en proceso o en prueba.
  - 🟢 **Completado**: terminado o descartado.

### De la idea a `dev`

1. **Todo empieza por un *issue***, con su plantilla: «error» o «propuesta». Nada se programa sin
   él, aunque sea una idea que se haya comentado de palabra.
2. **Se aprueba entre los dos**, sea un error o una propuesta: con un comentario de cada uno en el
   *issue* («aprobado»). Hasta entonces se debate en los comentarios.
   - Si se descarta, se cierra como *not planned*, con el motivo.
3. **Asígnatelo antes de empezar** y pásalo a 🟡 Completando: así nadie trabaja dos veces en lo
   mismo. Solo se coge un *issue* aprobado que no tenga a nadie asignado.
4. **Una rama por *issue***, desde `dev`, con su número: `feat/22-rally-por-etapas`,
   `fix/21-colisiones`.
   - Si ya existe, se trabaja en ella: no se crea otra, aunque sea para cambiarle el nombre.
   - Mientras no esté terminada, no se le une `dev`: no lo necesita para avanzar.
5. **Al terminarla, se une a `dev`** desde su *pull request*. Si antes tiene conflictos con `dev`,
   se traen los cambios de `dev` a la rama (`git merge dev` desde la rama: «Merge branch 'dev'
   into fix/21-colisiones») y se resuelven ahí. Nunca se crea una rama nueva desde `dev` para
   unirle la del *issue*.
6. **La *pull request*** va contra `dev`, con `Closes #N` en la descripción: al unirla, el *issue*
   se cierra solo y pasa a 🟢 Completado.

### Antes de trabajar

Antes de empezar, de crear una rama o de unirla, consulta el estado del repositorio en GitHub:

- `git fetch`, `gh issue list` y `gh pr list`: *issues* y *pull requests* nuevos, ramas nuevas o
  actualizadas.
- Cuenta qué ha cambiado antes de seguir, y cómo puede afectar a lo que vas a hacer:
  - conflictos con tu rama;
  - una versión o un protocolo que ya ha subido otra rama;
  - trabajo que ya ha hecho o ha empezado otra persona.

### Etiquetas

Solo dicen de qué tipo es un *issue*; su estado está en el tablero.

| Etiqueta        | Para qué                                                   |
| --------------- | ---------------------------------------------------------- |
| `bug`           | Algo no funciona como debería.                             |
| `enhancement`   | Algo nuevo en el mod, o un cambio en cómo funciona.        |
| `documentation` | Solo cambia la documentación o las herramientas.           |
| `invalid`       | No era un error (se cierra como *not planned*).            |
| `duplicate`     | Ya hay otro *issue* para lo mismo (se cierra enlazándolo). |
