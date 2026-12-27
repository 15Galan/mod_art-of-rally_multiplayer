using System.Collections.Generic;
using Steamworks;
using UnityEngine;

namespace ArtOfRallyMultiplayer
{
    /// <summary>
    /// Carrera en marcha vista desde la sala: quien entra con una carrera empezada (o vuelve antes a
    /// la sala) recibe del anfitrión su plan, sin entrar en ella, para ver la clasificación en
    /// directo. Entra en la siguiente como uno más: la parrilla se hace con los que estén en la sala.
    /// </summary>
    public sealed partial class Mp
    {
        const float RaceInfoInterval = 2f;
        /// <summary>Carrera en marcha en la que no estás (null si no hay).</summary>
        internal RacePlan LiveRace;
        float nextRaceInfo, lastRaceInfoAt;

        void TickLiveRace(float now)
        {
            if (!InRoom) { LiveRace = null; return; }
            if (IsHost)
            {
                if (!RaceActive || Plan == null || now < nextRaceInfo) return;
                nextRaceInfo = now + RaceInfoInterval;
                foreach (var p in Peers.Values)
                {
                    if (IsBot(p.Id)) continue;
                    if (p.RaceId == Plan.RaceId || p.Phase > Phase.Setup) continue; // está en la carrera
                    Send(p.Id, Packet.Build(Msg.RaceInfo, Plan.Write), true);
                }
                return;
            }
            if (LiveRace == null) return;
            // Hay otra carrera en preparación, o el anfitrión ya no la está corriendo.
            if (RaceActive || Plan != null || GuestHostChoosing || now - lastRaceInfoAt > RaceInfoInterval * 3f)
            {
                LiveRace = null;
                Plugin.Log.LogInfo("Live race: over.");
            }
        }

        void OnRaceInfo(RacePlan p)
        {
            if (RaceActive || Plan != null || GuestHostChoosing) return;
            if (LiveRace == null || LiveRace.RaceId != p.RaceId)
                Plugin.Log.LogInfo("Live race: " + p.StageName + ", " + p.Grid.Count + " drivers. You will join the next one.");
            LiveRace = p;
            lastRaceInfoAt = Time.realtimeSinceStartup;
        }

        /// <summary>Clasificación de la carrera en marcha: como Standings(), con los de su parrilla.</summary>
        internal List<(CSteamID id, Phase phase, float progress, int ms)> LiveStandings()
        {
            var list = new List<(CSteamID, Phase, float, int)>();
            if (LiveRace == null) return list;
            foreach (ulong g in LiveRace.Grid)
            {
                var id = new CSteamID(g);
                if (id == Me) list.Add((id, Phase.Menu, 0f, -1)); // volvió antes a la sala
                else if (Peers.TryGetValue(g, out var p))
                {
                    bool inRace = p.RaceId == LiveRace.RaceId;
                    var ph = inRace ? p.Phase : Phase.Menu;
                    list.Add((id, ph, ph == Phase.Finished ? 1f : p.Progress, p.FinishMs));
                }
            }
            int Rank(Phase ph) => ph == Phase.Finished ? 0 : ph == Phase.Dnf || ph < Phase.Loading ? 2 : 1;
            list.Sort((a, b) =>
            {
                int ra = Rank(a.Item2), rb = Rank(b.Item2);
                if (ra != rb) return ra.CompareTo(rb);
                if (ra == 0) return a.Item4.CompareTo(b.Item4);
                return b.Item3.CompareTo(a.Item3);
            });
            return list;
        }

        /// <summary>Columna derecha de la sala: la carrera en marcha en lugar de los amigos.</summary>
        void RefreshLiveRace()
        {
            bool live = LiveRace != null;
            roomFriendsHeader.gameObject.SetActive(!live);
            roomFriends.gameObject.SetActive(!live);
            liveHeader.gameObject.SetActive(live);
            liveSub.gameObject.SetActive(live);
            liveNote.gameObject.SetActive(live);
            var standings = live ? LiveStandings() : null;
            for (int i = 0; i < liveRows.Count; i++) liveRows[i].gameObject.SetActive(live && i < standings.Count);
            if (!live) return;

            var sub = new List<string>
            {
                AreaManager.GetAreaStringLocalized((AreaManager.Areas)LiveRace.Area),
                LiveRace.StageName.ToLower(),
                Location.GetWeatherString((ConditionTypes.Weather)LiveRace.Weather).ToLower(),
            };
            if (LiveRace.Rally != null) sub.Insert(0, "rally: tramo " + (LiveRace.Rally.Index + 1) + " de " + LiveRace.Rally.StageCount);
            liveSub.text = string.Join("  ·  ", sub);
            liveHeader.text = LiveRace.Rally != null ? "rally en marcha" : "carrera en marcha";
            liveNote.text = LiveRace.Rally != null ? "Podrás correr cuando termine el rally." : "Entrarás en la siguiente carrera.";

            int leaderMs = standings.Count > 0 && standings[0].phase == Phase.Finished ? standings[0].ms : -1;
            for (int i = 0; i < standings.Count; i++)
            {
                var s = standings[i];
                string state, extra = null;
                if (s.phase == Phase.Finished)
                {
                    state = FormatTime(s.ms);
                    if (leaderMs >= 0 && i > 0) extra = "+" + FormatTime(s.ms - leaderMs);
                }
                else if (s.phase == Phase.Dnf) state = "sin terminar";
                else if (s.phase == Phase.Racing) { state = "en carrera"; extra = Mathf.RoundToInt(s.progress * 100f) + " %"; }
                else if (s.phase >= Phase.Loading) state = "en la salida";
                else state = "en la sala";
                var row = liveRows[i];
                row.Highlight = s.id == Me;
                row.Set(s.phase == Phase.Finished ? (i + 1).ToString() : "–", Trim(NameOf(s.id), 24), state, extra);
            }
        }
    }
}
