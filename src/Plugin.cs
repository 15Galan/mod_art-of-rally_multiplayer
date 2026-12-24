using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace ArtOfRallyMultijugador
{
    [BepInPlugin(Guid, Name, Version)]
    [BepInProcess("artofrally.exe")]
    [BepInProcess("artofrally.x64")]
    [BepInProcess("artofrally")]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "es.srgalan.artofrally.multijugador";
        public const string Name = "Multijugador";
        public const string Version = "1.0.0";

        /// <summary>Versión del protocolo de red. Todos los jugadores deben tener la misma.</summary>
        public const int ProtocolVersion = 1;

        internal static ManualLogSource Log;

        private void Awake()
        {
            Log = Logger;
            new Harmony(Guid).PatchAll(typeof(Plugin).Assembly);

            var root = new GameObject("Multijugador");
            DontDestroyOnLoad(root);
            root.hideFlags = HideFlags.HideAndDontSave;
            root.AddComponent<Mp>();

            Logger.LogInfo($"Multijugador {Version} cargado.");
        }
    }
}
