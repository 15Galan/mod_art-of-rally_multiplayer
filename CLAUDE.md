# CLAUDE.md

Mod de BepInEx 5 (HarmonyX, Unity 2019.4, net472, Steamworks.NET) que añade carreras simultáneas
con amigos de Steam a *art of rally*. Las normas del repositorio están en
[CONTRIBUTING.md](CONTRIBUTING.md): léelas antes de cambiar nada. Aquí va lo que necesitas saber
para trabajar como lo hacemos.

## Cómo trabajamos

- Habla en español con nosotros.
- Antes de empezar, consulta GitHub (`git fetch`, `gh issue list`, `gh pr list`) y cuenta qué ha
  cambiado y cómo afecta a lo que vas a hacer.
- Solo se trabaja en un *issue* aprobado (un comentario de cada uno de los dos) y asignado a quien
  te lo pide. Si no lo hay, propón abrirlo (plantilla «error» o «propuesta») en lugar de
  programar.
- Antes de programar algo que no sea trivial:
  - investiga el juego;
  - **propón el diseño**: qué se verá, cómo se comporta y qué tiene que decidir el usuario;
  - programa cuando lo aprueben.
- Al empezar un *issue*, asígnaselo a quien te lo pide y pásalo a 🟡 Completando en el tablero.
- Cada cambio va en su rama desde `dev`, con el número de su *issue* (`fix/21-colisiones`):
  - con commits atómicos;
  - en Conventional Commits, en español, sin el número del *issue* en el título;
  - **sin `Co-Authored-By`**.
- Si ya existe una rama para el *issue*, trabaja en ella: no crees otra, aunque sea para
  cambiarle el nombre. Si te piden crearla, avisa de que ya existe.
- No unas `dev` a una rama sin terminar.
- Al terminar una rama, se une a `dev` desde su *pull request*. Si antes tiene conflictos con
  `dev`, se trae `dev` a la rama (`git merge dev` desde ella), solo si te lo piden. Nunca crees una
  rama nueva desde `dev` para unirle la del *issue*.
- **Nunca** hagas *push* a `dev` ni a `master`, ni unas ramas, ni apruebes *pull requests*:
  - sube la rama y abre la *pull request* contra `dev` con `gh pr create`, con `Closes #N`;
  - la revisa y aprueba otra persona.
- Solo se reescribe el historial (`rebase`, `--amend`) de ramas que no se han subido.
- Al terminar un cambio:
  1. compila sin avisos;
  2. instala (`-p:Install=true`);
  3. pide que lo prueben en el juego, con capturas o el registro si algo falla;
  4. el *issue* sigue en 🟡 Completando del tablero hasta que se une su *pull request*.
- Al responder, di qué está probado en el juego y qué solo compila.
- Las preferencias de cada uno (rutas, cómo reiniciar el juego…) van en `CLAUDE.local.md`, que
  no se sube.

## Reglas del mod

- Todo con teclado y mando: nada de cursor de ratón.
- Las pantallas se hacen con el kit de `src/Ui/` (piezas clonadas del menú del juego):
  - no con IMGUI;
  - solo el HUD de carrera y los avisos usan IMGUI (`Mp.Gui.cs`).
- Nombres, código y registro en inglés; comentarios y textos de la interfaz en español.
- Si cambia un mensaje de red, sube `Plugin.ProtocolVersion`.
- Nunca añadas al repositorio código descompilado del juego ni sus DLL. Descompila en
  `decompiled/` (ver [CONTRIBUTING.md](CONTRIBUTING.md)).

## Probar

- Compilar e instalar:
  - con Nix: `nix develop path:. -c dotnet build -c Release -p:Install=true`;
  - sin Nix: `dotnet build -c Release -p:Install=true -p:GameDir=…`;
  - si el juego está abierto, hay que reiniciarlo.
- Sin otros jugadores:
  - pon `[Testing] TestDrivers = true` en `BepInEx/config/es.srgalan.artofrally.multiplayer.cfg`;
  - en la sala aparece «añadir piloto de prueba»;
  - son pilotos simulados por el anfitrión: solo existen en su juego.
- Registros:
  - el del mod: `<juego>/BepInEx/LogOutput.log`;
  - el de Unity: `Player.log` (rutas en [CONTRIBUTING.md](CONTRIBUTING.md));
  - si el fallo es de red, pídelos de todos los jugadores.

## Cómo funciona el juego por dentro

Lo que hemos aprendido descompilándolo; compruébalo en `decompiled/` antes de fiarte.

- **Modo de juego**: el multijugador usa por dentro la contrarreloj (`GAME_MODES.TIME_ATTACK`).
  - El mod rellena sus datos con el plan del anfitrión.
  - `RallyManager.LoadFirstStage` carga el tramo.
  - `SceneLoader.LoadLevel(3)` vuelve al menú principal.
- **Interfaz**: `UIManager.Instance.PanelManager` (prefab `Resources/Prefabs/UI`).
  - En la escena del tramo, «Main Menu» está inactivo: las pantallas del mod cuelgan de
    `Stage/Intro` o `Stage/StageOver`.
  - `Panel.IsBasePanel` evita que «atrás» cierre una pantalla.
- **Salida del tramo**:
  1. `StageIntroCinematic` pasa a `IN_PRE_STAGE_SCREEN` y llama a
     `PanelManager.AddPanelClearHistory(preStageScreen)`; el mod pone ahí su parrilla.
  2. `PreStageScreen.StartStageIgnoreRepairs` pasa a `WAITING_TO_BEGIN`.
  3. `PreStageScreen.TransitionToRacing`: el mod espera la salida del anfitrión.
  4. Cuenta atrás y `UNDERWAY`.
- **Meta o abandono**:
  1. `EventManager.OnEventOver(isTerminalDamage)` y `HudManager.OnStageOver`.
  2. `FINISHING_STAGE_ANIMATION`: cámara lenta (`timeScale` 0.15).
  3. `ReplayManager.StartReplay` y el panel `postStageScreen`.
  - En multijugador no hay repetición: pasa a `FINISHED` (ver `NoReplayPatch`).
  - El panel se cambia por los resultados del mod.
- **Pausa**: `EventManager.ToggleStagePaused` pone `PAUSED` y `timeScale` 0.
  - En multijugador, el mod abre el menú sin detener la carrera (`Mp.Pause.cs`).
  - `PauseScreen.Start` se ejecuta la primera vez que se abre.
- **Fuera de pista**: `OutOfBoundsManager.FixedUpdate` recoloca el coche si:
  - se aleja más de 17 m de los waypoints;
  - o va por detrás del de salida (el mod lo salta en la zona de parrilla).
- **Cámaras**: `CameraManager` alterna entre `CarCameras` (persecución) y un `CinemachineBrain`.
  - Las de la repetición están en `ReplayCameras` (`ReplayCameraType`).
  - Cinemachine ignora las cámaras apagadas.
