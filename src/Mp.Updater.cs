using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;

namespace ArtOfRallyMultiplayer
{
    /// <summary>
    /// Actualización automática desde las versiones publicadas en GitHub. Al arrancar se consulta
    /// la última; si es más nueva, en el menú principal se ofrece instalarla. Se descarga su ZIP,
    /// se comprueba su firma SHA-256 (la que da GitHub) y se cambia la DLL del mod, que se usará
    /// al volver a abrir el juego. BepInEx y los instaladores no se tocan.
    /// </summary>
    public sealed partial class Mp
    {
        const string LatestReleaseApi = "https://api.github.com/repos/15Galan/mod_art-of-rally_multiplayer/releases/latest";
        const string PackagePrefix = "art_of_rally_Mod-Multiplayer-";
        /// <summary>Carpeta del mod dentro del ZIP (files/Multiplayer/ArtOfRallyMultiplayer.dll).</summary>
        const string PackageModFolder = "/files/Multiplayer/";

        /// <summary>El paquete del mod en una versión de GitHub.</summary>
        sealed class GitHubAsset { public string Name, Url, Digest; }

        enum UpdateState { Idle, Available, Asked, Installing, Done }
        UpdateState updateState;
        string updateVersion;
        GitHubAsset updatePackage;
        /// <summary>Diálogo propio: el de la sala se cierra solo al no estar en una.</summary>
        readonly Ui.KitConfirm updateConfirm = new Ui.KitConfirm();

        static string ModDll => typeof(Plugin).Assembly.Location;
        static string StagedDll => ModDll + ".new";
        static string OldDll => ModDll + ".old";
        static bool IsWindowsBuild => Application.platform == RuntimePlatform.WindowsPlayer;

        void StartUpdateCheck()
        {
            try { FinishPendingUpdate(); }
            catch (Exception e) { Plugin.Log.LogWarning("Could not finish a pending update: " + e.Message); }
            if (Plugin.CheckForUpdates.Value) StartCoroutine(CheckForUpdate());
        }

        IEnumerator CheckForUpdate()
        {
            using (var req = UnityWebRequest.Get(LatestReleaseApi))
            {
                req.timeout = 15;
                req.SetRequestHeader("Accept", "application/vnd.github+json");
                req.SetRequestHeader("User-Agent", "ArtOfRallyMultiplayer/" + Plugin.Version);
                yield return req.SendWebRequest();
                if (req.isNetworkError || req.isHttpError)
                {
                    Plugin.Log.LogInfo($"Update check failed: {req.error}");
                    yield break;
                }
                string json = req.downloadHandler.text;
                string tag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value;
                if (tag.Length == 0) { Plugin.Log.LogInfo("Update check: unreadable answer."); yield break; }
                if (CompareVersions(tag, Plugin.Version) <= 0)
                {
                    Plugin.Log.LogInfo($"Mod up to date ({Plugin.Version}; latest release {tag}).");
                    yield break;
                }
                var package = FindPackage(json);
                if (package == null)
                {
                    Plugin.Log.LogWarning($"Release {tag} has no mod package.");
                    yield break;
                }
                updateVersion = tag;
                updatePackage = package;
                updateState = UpdateState.Available;
                Plugin.Log.LogInfo($"Update available: {Plugin.Version} -> {updateVersion}.");
            }
        }

        /// <summary>
        /// Busca el ZIP del mod entre los ficheros de la versión: su enlace de descarga y la firma
        /// SHA-256 que da GitHub (del mismo fichero: entre su nombre y el siguiente).
        /// </summary>
        static GitHubAsset FindPackage(string json)
        {
            var url = Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]*/(" + Regex.Escape(PackagePrefix) + "[^\"/]*\\.zip))\"");
            if (!url.Success) return null;
            string name = url.Groups[2].Value;
            int start = json.IndexOf("\"name\":\"" + name + "\"", StringComparison.Ordinal);
            if (start < 0) start = 0;
            int end = json.IndexOf("\"browser_download_url\"", url.Index + url.Length, StringComparison.Ordinal);
            if (end < 0) end = json.Length;
            var digest = Regex.Match(json.Substring(start, end - start), "\"digest\"\\s*:\\s*\"(sha256:[0-9a-fA-F]{64})\"");
            return new GitHubAsset { Name = name, Url = url.Groups[1].Value, Digest = digest.Success ? digest.Groups[1].Value : null };
        }

        const string UpdateTitle = "nueva actualización de un mod";

        /// <summary>
        /// Separador entre versiones. «→» no está en la fuente del juego (Unity la dibuja con otra, en
        /// cursiva); «»» sí, porque la fuente tiene las comillas latinas.
        /// </summary>
        const string Arrow = "»";

        /// <summary>Pregunta en el menú principal (nunca en una sala ni en carrera).</summary>
        void TickUpdatePrompt()
        {
            if (updateState != UpdateState.Available || !OnMainPanel || InRoom || !Ui.Kit.Ready) return;
            updateState = UpdateState.Asked;
            // Al aceptar sigue abierta: muestra la descarga y el resultado en la misma pantalla.
            updateConfirm.Ask(UpdateTitle, "actualizar", () => StartCoroutine(InstallUpdate()), "ahora no",
                $"multijugador: v{Plugin.Version} {Arrow} {updateVersion}", closeOnYes: false);
        }

        IEnumerator InstallUpdate()
        {
            updateState = UpdateState.Installing;
            if (updateConfirm.IsOpen) updateConfirm.Wait(UpdateTitle, $"descargando multijugador {updateVersion}…");
            else ShowNotice($"descargando multijugador {updateVersion}…", 120f);
            byte[] zip = null;
            using (var req = UnityWebRequest.Get(updatePackage.Url))
            {
                req.timeout = 120;
                req.SetRequestHeader("User-Agent", "ArtOfRallyMultiplayer/" + Plugin.Version);
                yield return req.SendWebRequest();
                if (req.isNetworkError || req.isHttpError)
                    Plugin.Log.LogWarning($"Update download failed: {req.error}");
                else zip = req.downloadHandler.data;
            }

            string problem;
            if (zip == null) problem = "no se pudo descargar la actualización.";
            else
            {
                try { problem = ApplyUpdate(zip); }
                catch (Exception e)
                {
                    Plugin.Log.LogError("Could not install the update: " + e);
                    problem = "no se pudo instalar la actualización.";
                }
            }
            updateState = UpdateState.Done;
            Notice = null;
            if (problem != null)
            {
                string detail = problem + " descarga el ZIP a mano desde github.";
                if (updateConfirm.IsOpen) updateConfirm.Change("no se pudo actualizar el mod", "volver", null, "", detail);
                else ShowNotice(detail, 12f);
                yield break;
            }
            Plugin.Log.LogInfo($"Update {updateVersion} installed; it will be used after restarting the game.");
            string done = $"multijugador: {updateVersion} instalada. reinicia el juego para usarla.";
            if (updateConfirm.IsOpen)
                updateConfirm.Change("mod actualizado", "salir del juego", Application.Quit, "seguir jugando", done);
            else if (OnMainPanel && Ui.Kit.Ready)
                updateConfirm.Ask("mod actualizado", "salir del juego", Application.Quit, "seguir jugando", done);
            else ShowNotice($"multijugador {updateVersion} instalada: reinicia el juego para usarla.", 12f);
        }

        /// <summary>Comprueba el ZIP y deja la DLL nueva en su sitio. Devuelve el problema, o null.</summary>
        string ApplyUpdate(byte[] zip)
        {
            string digest = updatePackage.Digest ?? "";
            if (!digest.StartsWith("sha256:", StringComparison.Ordinal))
                return "la actualización no tiene firma, así que no se instala.";
            string actual;
            using (var sha = SHA256.Create())
                actual = BitConverter.ToString(sha.ComputeHash(zip)).Replace("-", "").ToLowerInvariant();
            if (actual != digest.Substring(7).ToLowerInvariant())
            {
                Plugin.Log.LogWarning($"Update digest mismatch: expected {digest}, got sha256:{actual}.");
                return "la firma de la actualización no coincide, así que no se instala.";
            }

            byte[] dll = null;
            string suffix = PackageModFolder + Path.GetFileName(ModDll);
            using (var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read))
                foreach (var entry in archive.Entries)
                {
                    if (!entry.FullName.Replace('\\', '/').EndsWith(suffix, StringComparison.Ordinal)) continue;
                    using (var s = entry.Open())
                    using (var ms = new MemoryStream())
                    {
                        s.CopyTo(ms);
                        dll = ms.ToArray();
                    }
                    break;
                }
            if (dll == null) return "la actualización no contiene el mod.";

            File.WriteAllBytes(StagedDll, dll);
            if (AssemblyName.GetAssemblyName(StagedDll).Name != typeof(Plugin).Assembly.GetName().Name)
            {
                File.Delete(StagedDll);
                return "la actualización no contiene el mod.";
            }
            ReplaceModDll();
            return null;
        }

        /// <summary>
        /// Cambia la DLL cargada por la nueva (<see cref="StagedDll"/>). En Linux se puede al momento;
        /// en Windows (y con Proton) el fichero está bloqueado mientras el juego está abierto, así que
        /// un script lo cambia en cuanto se cierra.
        /// </summary>
        static void ReplaceModDll()
        {
            try
            {
                if (File.Exists(OldDll)) File.Delete(OldDll);
                File.Move(ModDll, OldDll);
                try { File.Move(StagedDll, ModDll); }
                catch
                {
                    if (!File.Exists(ModDll)) File.Move(OldDll, ModDll);
                    throw;
                }
                try { File.Delete(OldDll); } catch { } // en Windows puede seguir bloqueada: al arrancar
                Plugin.Log.LogInfo("Mod DLL replaced.");
            }
            catch (Exception e) when (IsWindowsBuild && (e is IOException || e is UnauthorizedAccessException))
            {
                ReplaceOnExit();
            }
        }

        static void ReplaceOnExit()
        {
            string dir = Path.GetDirectoryName(ModDll);
            string script = Path.Combine(dir, "update.cmd");
            // Reintenta cada segundo hasta que el juego suelta la DLL (como mucho, 12 horas).
            File.WriteAllText(script, string.Join("\r\n",
                "@echo off",
                $"set \"DLL=%~dp0{Path.GetFileName(ModDll)}\"",
                "set /a TRIES=0",
                ":retry",
                "if not exist \"%DLL%.new\" goto done",
                "move /y \"%DLL%.new\" \"%DLL%\" >nul 2>&1",
                "if not errorlevel 1 goto done",
                "set /a TRIES+=1",
                "if %TRIES% geq 43200 goto done",
                "ping -n 2 127.0.0.1 >nul",
                "goto retry",
                ":done",
                "del \"%~f0\"",
                ""));
            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/c \"" + script + "\"",
                WorkingDirectory = dir,
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            Plugin.Log.LogInfo("Mod DLL in use: it will be replaced when the game closes.");
        }

        /// <summary>
        /// Al arrancar: borra la DLL antigua que haya quedado y, si una actualización no se llegó a
        /// aplicar (el script se interrumpió), lo vuelve a intentar.
        /// </summary>
        static void FinishPendingUpdate()
        {
            if (File.Exists(OldDll))
            {
                try { File.Delete(OldDll); } catch { }
            }
            if (!File.Exists(StagedDll)) return;
            Plugin.Log.LogInfo("Pending mod update found.");
            ReplaceModDll();
        }

        /// <summary>
        /// Compara versiones «vX.Y.Z» o «X.Y.Z»; con un sufijo («-beta.1») es anterior a la misma sin
        /// él (versionado semántico). Lo que no se entiende cuenta como 0.0.0.
        /// </summary>
        static int CompareVersions(string a, string b)
        {
            ParseVersion(a, out var na, out var pa);
            ParseVersion(b, out var nb, out var pb);
            for (int i = 0; i < 3; i++)
                if (na[i] != nb[i]) return na[i].CompareTo(nb[i]);
            if (pa == pb) return 0;
            if (pa == null) return 1;
            if (pb == null) return -1;
            return PreReleaseNumber(pa).CompareTo(PreReleaseNumber(pb));
        }

        static void ParseVersion(string s, out int[] numbers, out string preRelease)
        {
            numbers = new int[3];
            preRelease = null;
            s = (s ?? "").Trim().TrimStart('v', 'V');
            int dash = s.IndexOf('-');
            if (dash >= 0) { preRelease = s.Substring(dash + 1); s = s.Substring(0, dash); }
            var parts = s.Split('.');
            for (int i = 0; i < 3 && i < parts.Length; i++)
                int.TryParse(parts[i], out numbers[i]);
        }

        static int PreReleaseNumber(string preRelease)
        {
            int dot = preRelease.LastIndexOf('.');
            int.TryParse(dot >= 0 ? preRelease.Substring(dot + 1) : preRelease, out int n);
            return n;
        }
    }
}
