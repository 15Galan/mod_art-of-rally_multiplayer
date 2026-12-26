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

En el menú principal aparece la opción "multijugador". Todo se maneja
con el teclado o el mando, como el resto del juego.

LA SALA
  - Anfitrión: multijugador > crear sala. Invita a tus amigos desde
    "amigos conectados" o con "invitar desde steam". Puedes expulsar a
    cualquiera eligiéndolo en la lista de pilotos.
  - Invitados: acepta la invitación de Steam, o entra en
    multijugador > "salas de tus amigos".
  - Con 2 o más pilotos, el anfitrión pulsa "empezar carrera".

CROSSPLAY (STEAM Y EPIC GAMES, EN PRUEBAS)
  Viene desactivado: sin tocarlo, todo funciona como siempre con Steam.
  Una vez:
  - Instalad todos ZeroTier (zerotier.com). Uno crea una red gratuita, los
    demás se unen con el identificador de la red y él los autoriza.
  Para jugar:
  - En multijugador, poned "crossplay" en "sí".
  - Anfitrión: "crear sala" y pasa a los demás el ID de 4 cifras que sale
    a la derecha.
  - Invitados: "entrar en una sala" y teclead el ID (con el mando, con la
    cruceta y aceptar).
  - La primera vez, Windows puede preguntarle al anfitrión si permite el
    acceso a la red: hay que permitirlo TAMBIÉN en redes públicas.
  - Si el anfitrión se va, la sala se cierra.
  - Tu nombre es el de Steam; se puede cambiar con  PlayerName  en
    es.srgalan.artofrally.multiplayer.cfg

LAS CONDICIONES
  - El anfitrión elige país, tramo, sentido, clima, categoría y si hay
    colisiones entre coches. Cualquiera de ellas puede ser "aleatorio".
  - Los demás ven en directo lo que elige ("ver condiciones").

EL GARAJE
  - Elige coche y librea, y marca "listo".
  - Cuando el primero marca "listo" empieza una cuenta atrás de 30 s.
    Se sale al tramo cuando están todos listos o cuando se acaba.

LA SALIDA
  - Tras la introducción del tramo se ve la parrilla: dos columnas
    intercaladas, en orden al azar.
  - La salida es automática para todos a la vez cuando han llegado
    todos (como mucho, a los 30 s).

LA CARRERA
  - A la derecha verás la clasificación en directo.
  - La pausa no detiene la carrera: los demás siguen corriendo. Desde
    ella puedes "abandonar y espectar" o "abandonar y salir".
  - Cuando llega el primero, los demás tienen 60 s para terminar.

LOS RESULTADOS
  - Clasificación con tiempos y diferencias. Mientras alguien siga en el
    tramo, la cámara le sigue: "siguiendo" (el primero o un piloto
    concreto) y "cámara" (automática o helicóptero).
  - Anfitrión: "otra carrera" vuelve a las condiciones con todos.
    Cualquiera puede "volver a la sala".
  - Si entras en la sala con una carrera en marcha, verás su
    clasificación en directo y entrarás en la siguiente.

=====================================================================
ACTUALIZAR
=====================================================================

Desde la v1.2.0, al abrir el juego el mod busca una versión nueva y, si
la hay, pregunta si instalarla. Después basta con reiniciar el juego.
Para no buscarlas, pon  CheckForUpdates = false  en
    <carpeta del juego>/BepInEx/config/es.srgalan.artofrally.multiplayer.cfg

=====================================================================
PROBLEMAS
=====================================================================

  - No aparece "multijugador": BepInEx no está cargando. En Windows vuelve
    a ejecutar Install.bat. En Linux revisa las opciones de lanzamiento.
  - "No tienes el tramo": algún piloto no tiene el DLC de ese país.
  - "otra versión" o "La sala usa otra versión del mod": instalad todos
    el mismo ZIP.
  - Crossplay, no se encuentra la sala: comprobad el ID y que en ZeroTier
    estéis todos autorizados en la misma red. En el equipo del anfitrión,
    mirad que el cortafuegos permita art of rally en redes públicas.
  - Para cualquier fallo, envía el archivo
        <carpeta del juego>/BepInEx/LogOutput.log

DESINSTALAR
  Windows: Uninstall.bat     Linux: bash install-linux.sh --desinstalar
