using Steamworks;
using UnityEngine;

namespace ArtOfRallyMultijugador
{
    /// <summary>
    /// El juego oculta el cursor siempre (CursorManager) salvo en su panel de mods.
    /// Lo mostramos mientras haya interfaz del mod que se maneja con el ratón y,
    /// al terminar, lo devolvemos al estado en que lo tenía el juego.
    /// </summary>
    public sealed partial class Mp
    {
        bool cursorShown;
        bool cursorWasActive;

        /// <summary>¿Hay ahora mismo algún elemento del mod que se pulse con el ratón?</summary>
        bool WantsCursor()
        {
            if (InMainMenuScene)
            {
                if (LobbyWindowOpen) return true;
                // Aviso "X te invita a su sala" con botones unirse / ignorar
                return PendingInviteLobby != CSteamID.Nil && !InRoom;
            }
            // Botón "dar la salida ya" del anfitrión en la espera de salida
            return RaceActive && InRoom && IsHost && WaitingForStart && !GoReceived;
        }

        void LateUpdate()
        {
            bool want;
            try { want = WantsCursor(); }
            catch { want = false; }

            if (want && !cursorShown)
            {
                cursorWasActive = CursorManager.isActive;
                CursorManager.SetActive(true);
                cursorShown = true;
            }
            else if (!want && cursorShown)
            {
                CursorManager.SetActive(cursorWasActive);
                cursorShown = false;
            }

            // Algunas cámaras del juego vuelven a esconderlo por su cuenta: lo reafirmamos.
            if (cursorShown && (!Cursor.visible || Cursor.lockState == CursorLockMode.Locked))
            {
                Cursor.visible = true;
                Cursor.lockState = CursorLockMode.None;
            }
        }
    }
}
