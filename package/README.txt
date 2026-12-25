ART OF RALLY · MULTIJUGADOR
Carreras simultáneas (todos en el mismo tramo a la vez) con amigos de Steam.
Hasta 6 pilotos. Todos debéis tener instalada la MISMA versión del mod.

=====================================================================
INSTALACIÓN
=====================================================================

WINDOWS
  1. Cierra art of rally.
  2. Descomprime este ZIP (clic derecho > Extraer todo).
  3. Doble clic en  Install.bat
     (si Windows avisa "Windows protegió su PC": Más información > Ejecutar de todas formas)
  4. Abre el juego desde Steam. ¡Ya está!

LINUX (nativo o Proton)
  1. Cierra art of rally y descomprime este ZIP.
  2. En una terminal, dentro de la carpeta descomprimida:
         bash install-linux.sh
  3. Pon en Steam > art of rally > Propiedades > Opciones de lanzamiento
     la línea que te indica el instalador:
         nativo:  ./run_bepinex.sh %command%
         Proton:  WINEDLLOVERRIDES="winhttp=n,b" %command%

El instalador busca el juego solo, instala BepInEx (el cargador de mods)
si falta y copia el mod. Si no encuentra el juego te pedirá la carpeta
(Steam > art of rally > Propiedades > Archivos instalados > Explorar).

=====================================================================
CÓMO JUGAR
=====================================================================

En el menú principal aparece la opción "multijugador".

ANFITRIÓN
  1. multijugador > crear sala.
  2. Invita a tus amigos desde la lista de "amigos conectados", o pásales
     el código de sala (botón "copiar").
  3. Elige si hay colisiones entre coches (por defecto: sí).
     Puedes expulsar a cualquiera con "expulsar".
  4. Con 2 o más pilotos, pulsa "empezar carrera". Se abre el menú normal
     de contrarreloj: elige país, tramo, sentido, clima y categoría, y
     confirma. Después elige tu coche.

INVITADOS
  - Acepta la invitación de Steam (o multijugador > escribe el código > unirse).
  - Cuando el anfitrión confirma el tramo, el juego te lleva directamente
    al garaje con ese tramo ya elegido: elige y personaliza tu coche.

LA SALIDA
  - Cada uno pulsa "empezar" en la pantalla previa del tramo.
  - El juego espera a que estén todos listos y lanza la cuenta atrás a la
    vez para todos. El anfitrión puede "dar la salida ya" si alguien tarda.
  - Los coches salen en parrilla: dos columnas intercaladas (orden al azar).
  - Arriba a la izquierda verás la clasificación en directo; al llegar a
    meta, tu posición final.
  - Al terminar, volved al menú: el anfitrión puede elegir otro tramo
    directamente y los demás pasarán solos al garaje.

=====================================================================
PROBLEMAS
=====================================================================

  - No aparece "multijugador": BepInEx no está cargando. En Windows vuelve
    a ejecutar Install.bat. En Linux revisa las opciones de lanzamiento.
  - "No tienes el tramo": algún piloto no tiene el DLC de ese país.
  - "Otra versión del mod": instalad todos el mismo ZIP.
  - Para cualquier fallo, envía el archivo
        <carpeta del juego>/BepInEx/LogOutput.log

DESINSTALAR
  Windows: Uninstall.bat     Linux: bash install-linux.sh --desinstalar
