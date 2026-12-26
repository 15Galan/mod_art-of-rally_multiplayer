# Mod de *art of rally* para añadir multijugador

Carreras **simultáneas** con tus amigos de Steam en [*art of rally*](https://store.steampowered.com/app/550320/art_of_rally/):
todos en el mismo tramo a la vez, viendo los coches de los demás, hasta 6 pilotos.

Es un plugin de [BepInEx 5](https://github.com/BepInEx/BepInEx). La misma DLL funciona en
Windows, en Linux nativo y con Proton.

## Qué incluye

- **Salas solo para amigos**:
  - crea una sala e invita desde la lista de amigos conectados o desde Steam;
  - o entra en la sala de un amigo.
- **Crossplay entre Steam y Epic Games** (en pruebas, desactivado por defecto):
  - se activa en «multijugador» y se entra con el ID de la sala;
  - todos tienen que estar en la misma red de [ZeroTier](https://www.zerotier.com/).
- **Condiciones**:
  - el anfitrión elige país, tramo, sentido, clima, categoría y colisiones;
  - cualquiera de ellas puede ser «aleatorio»;
  - los demás lo ven en directo.
- **Garaje**: cada piloto elige coche y librea, con los coches de todos en la escena.
- **Parrilla de salida** tras la introducción del tramo, con salida simultánea y automática.
- **Carrera**:
  - clasificación en directo;
  - una pausa que no detiene la carrera.
- **Resultados**:
  - tiempos y diferencias;
  - 60 s para terminar desde que llega el primero.
- **Modo espectador**: al terminar, las cámaras de la repetición siguen a quien siga en el tramo.
- **«Otra carrera»** sin salir de la sala.
  - Quien entra con una carrera en marcha ve su clasificación y se une a la siguiente.
- **Menú principal** separado en «un jugador», con los modos del juego, y «multijugador».
- **Actualización automática**: al abrir el juego, ofrece instalar la versión nueva del mod.

Todo se maneja con el teclado o el mando, con pantallas hechas a partir de las del propio juego.

## Instalación

1. Descarga el `.zip` de la última versión en
   [versiones](https://github.com/15Galan/mod_art-of-rally_multiplayer/releases).
2. Cierra el juego y descomprime el `.zip`.
3. Instala:
   - **Windows**: doble clic en `Install.bat`.
   - **Linux**:
     - ejecuta `bash install-linux.sh`;
     - añade en Steam las opciones de lanzamiento que te indique.
4. Abre el juego: en el menú principal aparece «multijugador».

El instalador pone BepInEx si falta. Las instrucciones completas, también para desinstalar,
están en el `README.txt` del `.zip` ([`package/README.txt`](package/README.txt)).

**Todos los pilotos necesitáis la misma versión del mod**. Sin crossplay, también la versión de
Steam del juego. Para correr en un país de un DLC, todos tenéis que tenerlo.

A partir de la v1.2.0 no hace falta volver a instalarlo: al abrir el juego, el mod busca una
versión nueva y, si la hay, ofrece instalarla. Se puede desactivar con `CheckForUpdates = false`
en `BepInEx/config/es.srgalan.artofrally.multiplayer.cfg`.

## Compilar desde el código

Hace falta el juego instalado con BepInEx 5 y el [SDK de .NET 8](https://dotnet.microsoft.com/download):

```sh
dotnet build -c Release -p:Install=true                    # ruta de Steam por defecto
dotnet build -c Release -p:Install=true -p:GameDir="<ruta del juego>"
```

Con [Nix](https://nixos.org/), `nix develop path:.` prepara el entorno. `./build-package.sh` genera
el `.zip` para repartir. Los detalles, en [CONTRIBUTING.md](CONTRIBUTING.md).

## Contribuir

Las ramas, los commits, cómo probar en el juego y cómo está organizado el código están en
[CONTRIBUTING.md](CONTRIBUTING.md). Si usas [Claude Code](https://claude.com/claude-code),
[CLAUDE.md](CLAUDE.md) le explica cómo trabajar en el repositorio.

## Licencia

El mod tiene [licencia MIT](LICENSE). El `.zip` incluye BepInEx, también con licencia MIT
(`LICENSE-BepInEx.txt`).

Este proyecto no está afiliado a Funselektor Labs. *art of rally* es de sus autores; el
repositorio no incluye código ni recursos del juego, y para usar el mod hace falta tenerlo.
