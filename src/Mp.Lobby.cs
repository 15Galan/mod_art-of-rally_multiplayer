using System.Collections.Generic;
using ArtOfRallyMultijugador.Ui;
using Steamworks;
using UnityEngine;
using UnityEngine.UI;

namespace ArtOfRallyMultijugador
{
    /// <summary>Pantallas de la sala hechas con el kit de interfaz (piezas del propio juego).</summary>
    public sealed partial class Mp
    {
        KitScreen entryScreen;
        KitButton entryInvite, entryCreate, entryJoin, entryPaste;
        KitInput entryCode;
        Text entryStatus;
        readonly KitConfirm confirm = new KitConfirm();
        string entryNavKey;

        internal bool EntryScreenOpen => entryScreen && entryScreen.IsTop;

        /// <summary>Texto de una línea (o varias) con ancho y alto fijos, alineado a la izquierda.</summary>
        static Text Line(Transform parent, Kit.TextKind kind, string text, float width, float height)
        {
            var t = Kit.Text(parent, kind, text);
            t.rectTransform.sizeDelta = new Vector2(width, height);
            t.alignment = TextAnchor.MiddleLeft;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        // ------------------------------------------------------------ crear o unirse

        void BuildEntryScreen()
        {
            if (entryScreen) return;
            var s = KitScreen.Create("Multijugador Entrada", "multijugador");
            var col = s.Column;
            Line(col, Kit.TextKind.Info, "Carreras simultáneas con tus amigos de Steam, hasta " + MaxPlayers + " pilotos.", 1000f, 40f);
            KitScreen.Space(col, 20f);
            entryInvite = KitButton.Create(col, "unirse a la invitación", () => { AcceptPendingInvite(); });
            entryCreate = KitButton.Create(col, "crear sala", CreateLobby);
            KitScreen.Space(col, 20f);
            Line(col, Kit.TextKind.Info, "¿Te han pasado un código? Escríbelo aquí:", 1000f, 40f);
            entryCode = KitInput.Create(col, "código de sala", 16, code => JoinByCode(code));
            entryCode.Filter = c =>
            {
                c = char.ToUpperInvariant(c);
                return c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '-' ? c : '\0';
            };
            entryJoin = KitButton.Create(col, "unirse con el código", () => JoinByCode(entryCode.Text));
            entryPaste = KitButton.Create(col, "pegar código", () =>
                entryCode.Text = (GUIUtility.systemCopyBuffer ?? "").Trim().ToUpperInvariant());
            KitScreen.Space(col, 20f);
            entryStatus = Line(col, Kit.TextKind.Info, "", 1000f, 80f);
            s.Pushed = () => { Error = null; entryNavKey = null; };
            entryScreen = s;
        }

        void TickEntryScreen()
        {
            if (!entryScreen || !entryScreen.InStack) return;
            bool invite = PendingInviteLobby != CSteamID.Nil;
            entryInvite.gameObject.SetActive(invite);
            if (invite) entryInvite.Text = "unirse a la sala de " + Trim(SteamFriends.GetFriendPersonaName(PendingInviteFrom), 24);
            bool can = SteamReady && !Busy;
            entryInvite.SetEnabled(can);
            entryCreate.SetEnabled(can);
            entryJoin.SetEnabled(can && !string.IsNullOrEmpty(entryCode.Text));
            entryPaste.SetEnabled(can);
            entryCode.Field.interactable = can;

            entryStatus.text = !SteamReady ? "Steam no está disponible. Este mod necesita la versión de Steam del juego."
                             : !string.IsNullOrEmpty(Error) ? Error
                             : Status ?? "También puedes aceptar una invitación desde Steam.";

            // Navegación: se rehace solo cuando cambia lo que se puede seleccionar.
            string key = invite + "|" + can + "|" + entryJoin.interactable;
            if (key == entryNavKey) return;
            entryNavKey = key;
            KitScreen.LinkVertical(new Selectable[] { entryInvite, entryCreate, entryCode.Field, entryJoin, entryPaste });
        }

        /// <summary>Abre la pantalla de entrada (o pasa a ella si ya hay otra del mod abierta).</summary>
        void ShowEntryScreen()
        {
            BuildEntryScreen();
            if (entryScreen.IsTop) return;
            entryScreen.Push(PendingInviteLobby != CSteamID.Nil ? entryInvite.gameObject : entryCreate.gameObject);
        }
    }
}
