using System.Collections.Generic;
using Steamworks;
using UnityEngine;

namespace ArtOfRallyMultiplayer
{
    /// <summary>
    /// Crossplay: con la opción activada en «multijugador», las salas se abren en la red de ZeroTier
    /// (ver CrossRoom) y se entra con su ID, en lugar de con Steam. Desactivada, no interviene.
    /// Todo lo demás (condiciones, garaje, carrera…) es común: a los pilotos de estas salas se les
    /// da un identificador inventado con el formato de los de Steam, como a los de prueba.
    /// </summary>
    public sealed partial class Mp
    {
        CrossRoom cross;        // conexión en uso: creando, buscando o dentro de una sala
        bool crossIn;           // se está en una sala de crossplay
        bool crossAlone;        // la sala se ha cerrado en plena carrera: se termina en solitario
        CSteamID crossMe, crossHost;
        readonly List<CSteamID> crossMembers = new List<CSteamID>();
        readonly Dictionary<ulong, string> crossNames = new Dictionary<ulong, string>();

        /// <summary>Opción «crossplay» de la pantalla de entrada (se recuerda entre partidas).</summary>
        internal bool Crossplay => Plugin.Crossplay.Value;
        internal bool InCrossRoom => crossIn;
        /// <summary>ID de la sala de crossplay, para pasárselo a los demás.</summary>
        internal int CrossCode => cross != null ? cross.Code : 0;

        internal void SetCrossplay(bool on)
        {
            if (Crossplay == on || Busy || InRoom) return;
            Plugin.Crossplay.Value = on;
            Error = Status = null;
            Friends.Clear();
            ForceFriendsRefresh();
            Plugin.Log.LogInfo("Crossplay " + (on ? "on." : "off."));
        }

        /// <summary>«crear sala»: de Steam o de crossplay, según la opción.</summary>
        internal void CreateRoom()
        {
            if (!Crossplay) { CreateLobby(); return; }
            if (Busy || InRoom) return;
            Busy = true; Error = null; Status = "Creando sala…";
            cross = CrossRoom.Create(CrossName(), Plugin.ProtocolVersion, MaxPlayers);
        }

        internal void JoinCrossRoom(int code)
        {
            if (!Crossplay || Busy || InRoom) return;
            Error = null;
            if (code < CrossRoom.MinCode || code > CrossRoom.MaxCode) { Error = "El ID de la sala va del " + CrossRoom.MinCode + " al " + CrossRoom.MaxCode + "."; return; }
            Busy = true; Status = "Buscando la sala " + code + "…";
            cross = CrossRoom.Join(code, CrossName(), Plugin.ProtocolVersion);
        }

        /// <summary>Deja de crear o buscar una sala; dentro de ella no hace nada.</summary>
        void CancelCross()
        {
            if (cross == null || crossIn) return;
            DropCross();
            Busy = false;
            Status = null;
        }

        /// <summary>Tu nombre en estas salas: el de la configuración o, si no, el de Steam.</summary>
        string CrossName()
        {
            string name = Plugin.PlayerName.Value;
            if (!string.IsNullOrWhiteSpace(name)) return name.Trim();
            return SteamReady ? SteamFriends.GetPersonaName() : "piloto " + Random.Range(100, 1000);
        }

        void TickCross()
        {
            if (cross == null) return;
            LogCross();
            var state = cross.State;
            if (!crossIn)
            {
                if (state == CrossState.InRoom) EnterCross();
                else if (state == CrossState.Closed)
                {
                    string why = CrossEndText(cross.End);
                    DropCross();
                    Busy = false; Status = null; Error = why;
                }
                return;
            }
            if (crossAlone)
            {
                if (RaceActive) return;
                againAfterMenu = false;
                LeaveLobby();
                Error = "El anfitrión ya no está: la sala se ha cerrado.";
                ShowNotice(Error);
                return;
            }
            if (state == CrossState.Closed)
            {
                var end = cross.End;
                if (RaceActive && (end == CrossEnd.HostLeft || end == CrossEnd.Lost))
                {
                    // Como si el anfitrión te dejara la sala: tu carrera sigue y se cierra con normalidad.
                    crossAlone = true;
                    crossHost = crossMe;
                    crossMembers.Clear();
                    crossMembers.Add(crossMe);
                    RefreshMembers();
                    ShowNotice("Se ha perdido la sala: terminas la carrera en solitario.", 8f);
                    return;
                }
                string why = CrossEndText(end);
                LeaveLobby();
                Error = why;
                ShowNotice(why);
                return;
            }
            if (ReadCrossMembers())
            {
                RefreshMembers();
                SendStateNow();
            }
        }

        void PumpCross()
        {
            while (crossIn && cross.TryReceive(out ulong from, out byte[] data))
            {
                if (!Peers.TryGetValue(from, out var peer))
                {
                    ReadCrossMembers();
                    RefreshMembers();
                    if (!Peers.TryGetValue(from, out peer)) continue; // ya no está en la sala
                }
                Read(peer, data, data.Length);
            }
        }

        void EnterCross()
        {
            Busy = false; Status = null; Error = null;
            crossMe = new CSteamID(cross.MyId);
            crossHost = new CSteamID(cross.HostId);
            crossIn = true;
            Friends.Clear();
            ReadCrossMembers();
            RefreshMembers();
            SendStateNow();
            Plugin.Log.LogInfo(cross.IsHost ? "Crossplay room created." : "You joined the crossplay room of " + NameOf(crossHost) + ".");
            if (!cross.IsHost) OnEnteredRoom();
        }

        /// <summary>Copia la lista de pilotos de la conexión; true si ha cambiado.</summary>
        bool ReadCrossMembers()
        {
            var list = cross.Members();
            if (list.Count == 0) return false; // cerrándose: se trata en la siguiente pasada
            bool same = list.Count == crossMembers.Count;
            for (int i = 0; same && i < list.Count; i++) same = list[i].Key == crossMembers[i].m_SteamID;
            if (same) return false;
            crossMembers.Clear();
            crossNames.Clear();
            foreach (var m in list)
            {
                crossMembers.Add(new CSteamID(m.Key));
                crossNames[m.Key] = m.Value;
            }
            return true;
        }

        string CrossNameOf(CSteamID id) => crossNames.TryGetValue(id.m_SteamID, out string name) ? name : "piloto";

        /// <summary>Suelta la conexión (avisa a los demás si se estaba en la sala).</summary>
        void DropCross()
        {
            if (cross == null) return;
            cross.Close();
            LogCross();
            cross = null;
            crossIn = crossAlone = false;
            crossMembers.Clear();
            crossNames.Clear();
        }

        void LogCross()
        {
            while (cross.TryLog(out string line)) Plugin.Log.LogInfo(line);
        }

        /// <summary>Aviso si no se ve ZeroTier en este equipo (null si parece que está).</summary>
        internal string ZeroTierWarning => cross == null || cross.ZeroTierSeen ? null
            : "No encuentro ZeroTier conectado en este equipo.";

        string CrossEndText(CrossEnd end)
        {
            string zeroTier = ZeroTierWarning;
            switch (end)
            {
                case CrossEnd.NotFound:
                    return "Nadie tiene abierta la sala " + CrossCode + ". " + (zeroTier ?? "Comprobad el ID y que estéis en la misma red de ZeroTier.");
                case CrossEnd.NoAnswer: return "La sala " + CrossCode + " no responde. Prueba otra vez.";
                case CrossEnd.Full: return "La sala está llena.";
                case CrossEnd.OtherVersion: return "La sala usa otra versión del mod. Instalad todos la misma versión.";
                case CrossEnd.Kicked: return "El anfitrión te ha expulsado de la sala.";
                case CrossEnd.HostLeft: return "El anfitrión ha cerrado la sala.";
                case CrossEnd.Lost: return "Se ha perdido la conexión con la sala.";
                case CrossEnd.NoSocket: return "No se pudo abrir la conexión de red del crossplay.";
            }
            return null;
        }
    }
}
