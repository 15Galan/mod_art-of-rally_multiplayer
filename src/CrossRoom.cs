using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace ArtOfRallyMultiplayer
{
    internal enum CrossState { Creating, Searching, Joining, InRoom, Closed }

    /// <summary>Por qué se ha cerrado (o no se ha podido abrir) una sala de crossplay.</summary>
    internal enum CrossEnd : byte
    {
        None = 0,
        Left = 1,          // has salido tú
        HostLeft = 2,      // el anfitrión ha cerrado la sala
        Kicked = 3,
        Lost = 4,          // sin noticias del anfitrión
        NotFound = 5,      // nadie tiene una sala con ese ID
        NoAnswer = 6,      // la sala existe, pero no contesta al entrar
        Full = 7,
        OtherVersion = 8,
        NoSocket = 9,      // no se ha podido abrir la conexión
    }

    /// <summary>
    /// Sala de crossplay: sin Steam, por UDP dentro de una red local o una red virtual (ZeroTier).
    /// <para>
    /// El anfitrión recibe un ID de 4 cifras y los demás lo buscan preguntando a toda la red. Los
    /// mensajes van directos entre pilotos y, si dos no se ven (un cortafuegos), a través del
    /// anfitrión. Tiene su propio hilo: mientras se carga un tramo, el juego se para varios
    /// segundos y la sala tiene que seguir contestando.
    /// </para>
    /// No depende de Unity ni de Steam. El formato de los mensajes cuenta como parte de
    /// Plugin.ProtocolVersion: si cambia, hay que subirla.
    /// </summary>
    internal sealed class CrossRoom
    {
        /// <summary>Puertos del anfitrión: el primero libre. Son varios por si ya está ocupado.</summary>
        internal const int FirstPort = 47810, PortCount = 4;
        internal const int MinCode = 1000, MaxCode = 9999;

        const uint Magic = 0x58524F41;       // «AORX»
        const double AskEvery = 0.3;         // repetición de búsquedas y peticiones de entrada (s)
        const double SearchTime = 3.5;
        const double SweepAt = 0.8;          // sin respuesta a la difusión: se pregunta equipo por equipo
        const double JoinTime = 5.0;
        const double CheckTime = 0.9;        // al crear: espera por si alguien ya usa ese ID
        const double AliveEvery = 0.5;
        const double RosterEvery = 1.0;
        const double Timeout = 15.0;         // sin noticias de alguien, se le da por perdido
        const double DirectFresh = 2.0;      // vigencia de «nos vemos directamente»
        const double FirstResend = 0.2, MaxResend = 0.8;
        const int Window = 64;               // mensajes fiables en vuelo por piloto
        const int MaxInbox = 2000;           // a partir de aquí se descartan los no fiables
        const int MaxPacket = 4096;
        const int MaxName = 32;

        enum Kind : byte
        {
            Query = 1, Found = 2, Join = 3, Welcome = 4, Refuse = 5,
            // A partir de aquí, mensajes de la sala: llevan su clave, el origen y el destino.
            Roster = 6, Bye = 7, Alive = 8, Data = 9, Reliable = 10, Ack = 11,
        }

        sealed class Outgoing
        {
            public uint Seq;
            public byte[] Data;
            public double SentAt = -1, Wait = FirstResend;
        }

        sealed class Member
        {
            public ulong Id;
            public string Name;
            public IPEndPoint EndPoint;
            public double Heard;                 // último mensaje suyo, por cualquier camino
            public double HeardDirect = -100;    // último mensaje suyo sin pasar por el anfitrión
            public bool HearsMe;                 // dice que los míos le llegan directamente
            public uint SendNext, ReceiveNext;
            public readonly List<Outgoing> Unacked = new List<Outgoing>();
            public readonly Dictionary<uint, byte[]> Early = new Dictionary<uint, byte[]>();
        }

        struct Incoming
        {
            public ulong From;
            public byte[] Data;
        }

        readonly object gate = new object();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly string myName;
        readonly int protocol, maxMembers;
        readonly bool host;
        readonly uint nonce = RandomUInt();
        readonly Dictionary<ulong, Member> members = new Dictionary<ulong, Member>(); // sin mí
        readonly List<ulong> order = new List<ulong>();    // orden de llegada, conmigo
        readonly Queue<Incoming> inbox = new Queue<Incoming>();
        readonly Queue<string> log = new Queue<string>();
        readonly HashSet<IPAddress> banned = new HashSet<IPAddress>();
        readonly byte[] buffer = new byte[65536];

        Socket socket;
        Thread thread;
        volatile bool stop;
        List<IPAddress> broadcast = new List<IPAddress>();
        List<IPAddress> neighbours = new List<IPAddress>(); // cada dirección de las redes de ZeroTier pequeñas
        CrossState state;
        CrossEnd end;
        int code;
        ulong token, hostId;
        IPEndPoint hostEndPoint;
        uint rosterVersion;
        double phaseAt, nextAsk, nextAlive, nextRoster, nextSweep = -1;

        internal readonly ulong MyId = NewId();
        internal bool IsHost => host;
        internal CrossState State { get { lock (gate) return state; } }
        internal CrossEnd End { get { lock (gate) return end; } }
        internal int Code { get { lock (gate) return code; } }
        internal ulong HostId { get { lock (gate) return hostId; } }
        /// <summary>false si se ha mirado y no hay ningún adaptador de ZeroTier conectado.</summary>
        internal bool ZeroTierSeen { get; private set; } = true;

        CrossRoom(bool host, int code, string name, int protocol, int maxMembers)
        {
            this.host = host;
            this.code = code;
            this.protocol = protocol;
            this.maxMembers = maxMembers;
            myName = CleanName(name);
            state = host ? CrossState.Creating : CrossState.Searching;
            thread = new Thread(Run) { IsBackground = true, Name = "MP crossplay" };
            thread.Start();
        }

        /// <summary>Abre una sala con un ID libre. Está lista cuando State pasa a InRoom.</summary>
        internal static CrossRoom Create(string name, int protocol, int maxMembers) =>
            new CrossRoom(true, NewCode(), name, protocol, maxMembers);

        /// <summary>Busca en la red la sala con ese ID y entra en ella.</summary>
        internal static CrossRoom Join(int code, string name, int protocol) =>
            new CrossRoom(false, code, name, protocol, 0);

        // ------------------------------------------------------------ desde el juego

        /// <summary>Pilotos de la sala, contándote, con el anfitrión primero.</summary>
        internal List<KeyValuePair<ulong, string>> Members()
        {
            var list = new List<KeyValuePair<ulong, string>>();
            lock (gate)
            {
                if (state != CrossState.InRoom) return list;
                foreach (ulong id in order)
                    list.Add(new KeyValuePair<ulong, string>(id, id == MyId ? myName : members.TryGetValue(id, out var m) ? m.Name : ""));
            }
            return list;
        }

        internal void Send(ulong to, byte[] data, bool reliable)
        {
            lock (gate)
            {
                if (state != CrossState.InRoom || !members.TryGetValue(to, out var m)) return;
                if (!reliable)
                {
                    SendRoom(m, Route(m), Kind.Data, w => w.Write(data));
                    return;
                }
                m.Unacked.Add(new Outgoing { Seq = m.SendNext++, Data = data });
                FlushReliable(m, Now);
            }
        }

        internal bool TryReceive(out ulong from, out byte[] data)
        {
            lock (gate)
            {
                if (inbox.Count == 0) { from = 0; data = null; return false; }
                var p = inbox.Dequeue();
                from = p.From; data = p.Data;
                return true;
            }
        }

        /// <summary>Líneas para el registro (se escriben desde el hilo del juego).</summary>
        internal bool TryLog(out string line)
        {
            lock (gate)
            {
                line = log.Count > 0 ? log.Dequeue() : null;
                return line != null;
            }
        }

        /// <summary>Anfitrión: echa a un piloto y no le deja volver a esta sala.</summary>
        internal void Kick(ulong id)
        {
            lock (gate)
            {
                if (!host || !members.TryGetValue(id, out var m)) return;
                banned.Add(m.EndPoint.Address);
                SendBye(m, CrossEnd.Kicked);
                Remove(m, "kicked");
            }
        }

        /// <summary>Sale de la sala (el anfitrión la cierra para todos) y libera la conexión.</summary>
        internal void Close()
        {
            lock (gate)
            {
                if (state == CrossState.InRoom)
                {
                    if (host) foreach (var m in members.Values) SendBye(m, CrossEnd.HostLeft);
                    else if (members.TryGetValue(hostId, out var h)) SendBye(h, CrossEnd.Left);
                }
                Finish(CrossEnd.Left);
            }
            stop = true;
            if (thread != null && thread != Thread.CurrentThread) thread.Join(500);
            thread = null;
        }

        // ------------------------------------------------------------ hilo de red

        double Now => clock.Elapsed.TotalSeconds;

        void Run()
        {
            try
            {
                if (!Open()) { lock (gate) Finish(CrossEnd.NoSocket); return; }
                FindNetworks();
                lock (gate) phaseAt = Now;
                while (!stop)
                {
                    bool ready;
                    try { ready = socket.Poll(5000, SelectMode.SelectRead); }
                    catch (SocketException) { ready = false; Thread.Sleep(5); }
                    if (ready) Drain();
                    lock (gate)
                    {
                        if (state == CrossState.Closed) break;
                        Tick(Now);
                    }
                }
            }
            catch (Exception e)
            {
                lock (gate)
                {
                    log.Enqueue("Crossplay network stopped: " + e);
                    Finish(CrossEnd.Lost);
                }
            }
            finally
            {
                lock (gate)
                {
                    try { socket?.Close(); } catch { }
                    socket = null;
                }
            }
        }

        bool Open()
        {
            // Los invitados usan un puerto cualquiera; al anfitrión hay que poder encontrarlo.
            string problem = null;
            for (int i = 0; i < (host ? PortCount : 1); i++)
            {
                Socket s = null;
                try
                {
                    s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                    s.EnableBroadcast = true;
                    try { s.ReceiveBufferSize = s.SendBufferSize = 256 * 1024; } catch { }
                    // En Windows, un envío a un puerto cerrado haría fallar la siguiente lectura.
                    try { s.IOControl(-1744830452 /* SIO_UDP_CONNRESET */, new byte[] { 0, 0, 0, 0 }, null); } catch { }
                    s.Bind(new IPEndPoint(IPAddress.Any, host ? FirstPort + i : 0));
                    lock (gate)
                    {
                        socket = s;
                        log.Enqueue("Crossplay: listening on UDP port " + ((IPEndPoint)s.LocalEndPoint).Port + ".");
                    }
                    return true;
                }
                catch (SocketException e)
                {
                    problem = e.Message;
                    try { s?.Close(); } catch { }
                }
            }
            lock (gate) log.Enqueue("Crossplay: could not open a UDP port: " + problem);
            return false;
        }

        /// <summary>
        /// Direcciones de difusión de todas las redes del equipo. A 255.255.255.255 Windows solo lo
        /// envía por el adaptador con mayor prioridad, que no suele ser el de ZeroTier: hay que
        /// preguntar en cada red por su propia dirección.
        /// </summary>
        void FindNetworks()
        {
            var found = new List<IPAddress>();
            var each = new List<IPAddress>();
            var names = new List<string>();
            bool zeroTier = false, looked = false;
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    if (ni.OperationalStatus != OperationalStatus.Up && ni.OperationalStatus != OperationalStatus.Unknown) continue;
                    bool any = false;
                    bool zt = Contains(ni.Name, "zerotier") || Contains(ni.Description, "zerotier")
                              || ni.Name.StartsWith("zt", StringComparison.OrdinalIgnoreCase);
                    foreach (var a in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (a.Address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(a.Address)) continue;
                        any = true;
                        byte[] ip = a.Address.GetAddressBytes(), mask = null;
                        try { mask = a.IPv4Mask?.GetAddressBytes(); } catch { }
                        if (mask == null || mask.Length != 4 || mask[0] == 0)
                        {
                            // Sin máscara: los dos tamaños de red habituales.
                            Add(found, new IPAddress(new byte[] { ip[0], ip[1], ip[2], 255 }));
                            Add(found, new IPAddress(new byte[] { ip[0], ip[1], 255, 255 }));
                            continue;
                        }
                        if (zt && mask[0] == 255 && mask[1] == 255 && mask[2] == 255)
                            for (int i = (ip[3] & mask[3]) + 1; i < (ip[3] | (byte)~mask[3]); i++)
                                if (i != ip[3]) Add(each, new IPAddress(new byte[] { ip[0], ip[1], ip[2], (byte)i }));
                        for (int i = 0; i < 4; i++) ip[i] |= (byte)~mask[i];
                        Add(found, new IPAddress(ip));
                    }
                    if (!any) continue;
                    looked = true;
                    names.Add(ni.Description);
                    if (zt) zeroTier = true;
                }
            }
            catch (Exception e) { lock (gate) log.Enqueue("Crossplay: could not list the network adapters: " + e.Message); }
            Add(found, IPAddress.Broadcast);
            Add(found, IPAddress.Loopback); // otra copia del juego en este mismo equipo
            lock (gate)
            {
                broadcast = found;
                neighbours = each;
                ZeroTierSeen = zeroTier || !looked;
                log.Enqueue("Crossplay: " + names.Count + " network adapters (" + string.Join(", ", names) + "), ZeroTier " + (zeroTier ? "found." : "not found."));
            }
        }

        static void Add(List<IPAddress> list, IPAddress a) { if (!list.Contains(a)) list.Add(a); }
        static bool Contains(string text, string part) => text != null && text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;

        void Drain()
        {
            for (int i = 0; i < 500; i++)
            {
                int n;
                EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                try
                {
                    // No vale Available: con un mensaje vacío da 0 y se quedaría atascado delante.
                    if (i > 0 && !socket.Poll(0, SelectMode.SelectRead)) return;
                    n = socket.ReceiveFrom(buffer, ref from);
                }
                catch (SocketException) { return; }
                if (n < 5 || n > MaxPacket + 64) continue;
                lock (gate)
                {
                    if (state == CrossState.Closed) return;
                    try
                    {
                        using (var r = new BinaryReader(new MemoryStream(buffer, 0, n), Encoding.UTF8))
                            if (r.ReadUInt32() == Magic) Handle((Kind)r.ReadByte(), r, (IPEndPoint)from, n);
                    }
                    catch (IOException) { }        // mensaje cortado o ajeno al mod
                    catch (ArgumentException) { }
                    catch (FormatException) { }
                }
            }
        }

        void Tick(double now)
        {
            switch (state)
            {
                case CrossState.Creating:
                    if (now >= nextAsk) { nextAsk = now + AskEvery; Ask(); }
                    if (now - phaseAt < CheckTime) return;
                    token = ((ulong)RandomUInt() << 32) | RandomUInt();
                    hostId = MyId;
                    order.Add(MyId);
                    state = CrossState.InRoom;
                    log.Enqueue("Crossplay room " + code + " created.");
                    return;

                case CrossState.Searching:
                    if (now >= nextAsk) { nextAsk = now + AskEvery; Ask(); }
                    if (now >= (nextSweep < 0 ? phaseAt + SweepAt : nextSweep)) { nextSweep = now + 1.2; AskEach(); }
                    if (now - phaseAt >= SearchTime) Finish(CrossEnd.NotFound);
                    return;

                case CrossState.Joining:
                    if (now >= nextAsk)
                    {
                        nextAsk = now + AskEvery;
                        SendTo(hostEndPoint, Kind.Join, w => { w.Write((ushort)code); w.Write(MyId); w.Write(protocol); w.Write(myName); });
                    }
                    if (now - phaseAt >= JoinTime) Finish(CrossEnd.NoAnswer);
                    return;

                case CrossState.InRoom:
                    TickRoom(now);
                    return;
            }
        }

        void TickRoom(double now)
        {
            List<Member> lost = null;
            foreach (var m in members.Values)
            {
                FlushReliable(m, now);
                // Entre invitados no cuenta: quién está en la sala lo decide el anfitrión.
                if ((host || m.Id == hostId) && now - m.Heard > Timeout) (lost ?? (lost = new List<Member>())).Add(m);
            }
            if (lost != null)
            {
                if (!host) { Finish(CrossEnd.Lost); return; }
                foreach (var m in lost) Remove(m, "timed out");
            }
            if (now >= nextAlive)
            {
                nextAlive = now + AliveEvery;
                // Siempre por el camino directo: así se descubre si dos invitados se ven.
                foreach (var m in members.Values)
                {
                    bool hears = now - m.HeardDirect < DirectFresh;
                    SendRoom(m, m.EndPoint, Kind.Alive, w => w.Write(hears));
                }
            }
            if (host && now >= nextRoster) SendRoster(now);
        }

        // ------------------------------------------------------------ mensajes recibidos

        void Handle(Kind kind, BinaryReader r, IPEndPoint from, int length)
        {
            double now = Now;
            switch (kind)
            {
                case Kind.Query:
                    {
                        int asked = r.ReadUInt16();
                        uint n = r.ReadUInt32();
                        if (host && state == CrossState.InRoom && asked == code)
                            SendTo(from, Kind.Found, w => { w.Write(n); w.Write((ushort)code); w.Write(protocol); });
                        return;
                    }
                case Kind.Found:
                    {
                        if (r.ReadUInt32() != nonce || r.ReadUInt16() != code) return;
                        int theirs = r.ReadInt32();
                        if (state == CrossState.Creating)
                        {
                            log.Enqueue("Crossplay: room " + code + " already exists, trying another ID.");
                            code = NewCode();
                            phaseAt = now; nextAsk = 0;
                        }
                        else if (state == CrossState.Searching)
                        {
                            if (theirs != protocol) { Finish(CrossEnd.OtherVersion); return; }
                            log.Enqueue("Crossplay: room " + code + " found.");
                            hostEndPoint = from;
                            state = CrossState.Joining;
                            phaseAt = now; nextAsk = 0;
                        }
                        return;
                    }
                case Kind.Join:
                    if (host && state == CrossState.InRoom) HandleJoin(r, from, now);
                    return;
                case Kind.Welcome:
                    {
                        if (state != CrossState.Joining || !from.Equals(hostEndPoint) || r.ReadUInt64() != MyId) return;
                        token = r.ReadUInt64();
                        hostId = r.ReadUInt64();
                        rosterVersion = r.ReadUInt32() - 1; // vale desde esa lista de pilotos, en la que ya estás
                        return;
                    }
                case Kind.Refuse:
                    if (state == CrossState.Joining && from.Equals(hostEndPoint) && r.ReadUInt64() == MyId) Finish((CrossEnd)r.ReadByte());
                    return;
            }
            if (kind < Kind.Roster || kind > Kind.Ack || token == 0) return;
            if (state != CrossState.InRoom && !(state == CrossState.Joining && kind == Kind.Roster)) return;
            HandleRoom(kind, r, from, length, now);
        }

        void HandleJoin(BinaryReader r, IPEndPoint from, double now)
        {
            int asked = r.ReadUInt16();
            ulong id = r.ReadUInt64();
            int theirs = r.ReadInt32();
            string name = CleanName(r.ReadString());
            if (asked != code || id == MyId || id == 0) return;
            if (!members.TryGetValue(id, out var m))
            {
                CrossEnd no = banned.Contains(from.Address) ? CrossEnd.Kicked
                            : theirs != protocol ? CrossEnd.OtherVersion
                            : order.Count >= maxMembers ? CrossEnd.Full : CrossEnd.None;
                if (no != CrossEnd.None)
                {
                    SendTo(from, Kind.Refuse, w => { w.Write(id); w.Write((byte)no); });
                    return;
                }
                m = new Member { Id = id, Name = name, EndPoint = from, Heard = now };
                members[id] = m;
                order.Add(id);
                rosterVersion++;
                log.Enqueue("Crossplay: " + name + " joined.");
            }
            else if (!m.EndPoint.Equals(from)) return;
            // Se repite si vuelve a pedirlo: puede haberse perdido la respuesta.
            SendTo(from, Kind.Welcome, w => { w.Write(id); w.Write(token); w.Write(MyId); w.Write(rosterVersion); });
            SendRoster(now);
        }

        void HandleRoom(Kind kind, BinaryReader r, IPEndPoint from, int length, double now)
        {
            if (r.ReadUInt64() != token) return;
            ulong src = r.ReadUInt64(), dst = r.ReadUInt64();
            bool viaHost = !host && from.Equals(hostEndPoint);

            if (kind == Kind.Roster)
            {
                if (viaHost && src == hostId && dst == MyId) HandleRoster(r, now);
                return;
            }
            if (!members.TryGetValue(src, out var m))
            {
                // Alguien a quien ya se dio por perdido (o se expulsó) y no lo sabe.
                if (host && kind != Kind.Bye)
                    SendTo(from, Kind.Bye, w =>
                    {
                        w.Write(token); w.Write(MyId); w.Write(src);
                        w.Write((byte)(banned.Contains(from.Address) ? CrossEnd.Kicked : CrossEnd.Lost));
                    });
                return;
            }
            if (host || src == hostId)
            {
                if (!from.Equals(m.EndPoint)) return;
                m.HeardDirect = now;
            }
            else if (!viaHost)
            {
                // Otro invitado, en directo. Su dirección puede no ser la que ve el anfitrión.
                m.EndPoint = from;
                m.HeardDirect = now;
            }
            m.Heard = now;

            if (dst != MyId)
            {
                // Dos invitados que no se ven: el anfitrión hace de puente.
                if (host && kind >= Kind.Data && members.TryGetValue(dst, out var target)) SendRaw(buffer, length, target.EndPoint);
                return;
            }

            switch (kind)
            {
                case Kind.Bye:
                    {
                        var why = (CrossEnd)r.ReadByte();
                        if (host) Remove(m, "left");
                        else if (src == hostId) Finish(why);
                        return;
                    }
                case Kind.Alive:
                    m.HearsMe = r.ReadBoolean();
                    return;
                case Kind.Data:
                    if (inbox.Count < MaxInbox) Deliver(src, Rest(r, length));
                    return;
                case Kind.Reliable:
                    {
                        uint seq = r.ReadUInt32();
                        if (seq == m.ReceiveNext)
                        {
                            Deliver(src, Rest(r, length));
                            m.ReceiveNext++;
                            while (m.Early.TryGetValue(m.ReceiveNext, out var next))
                            {
                                m.Early.Remove(m.ReceiveNext++);
                                Deliver(src, next);
                            }
                        }
                        else if (seq > m.ReceiveNext && seq - m.ReceiveNext <= Window * 2) m.Early[seq] = Rest(r, length);
                        uint expected = m.ReceiveNext;
                        SendRoom(m, Route(m), Kind.Ack, w => w.Write(expected));
                        return;
                    }
                case Kind.Ack:
                    {
                        uint next = r.ReadUInt32();
                        int done = 0;
                        while (done < m.Unacked.Count && m.Unacked[done].Seq < next) done++;
                        if (done == 0) return;
                        m.Unacked.RemoveRange(0, done);
                        FlushReliable(m, now);
                        return;
                    }
            }
        }

        void HandleRoster(BinaryReader r, double now)
        {
            uint version = r.ReadUInt32();
            if (members.TryGetValue(hostId, out var h)) { h.Heard = h.HeardDirect = now; }
            if (version <= rosterVersion) return;
            int n = r.ReadByte();
            var list = new List<Member>();
            for (int i = 0; i < n; i++)
                list.Add(new Member { Id = r.ReadUInt64(), Name = CleanName(r.ReadString()), EndPoint = new IPEndPoint(new IPAddress(r.ReadBytes(4)), r.ReadUInt16()), Heard = now });
            if (!list.Exists(x => x.Id == MyId)) { Finish(CrossEnd.Lost); return; }
            rosterVersion = version;
            order.Clear();
            var present = new HashSet<ulong>();
            foreach (var x in list)
            {
                order.Add(x.Id);
                if (x.Id == MyId) continue;
                present.Add(x.Id);
                if (members.ContainsKey(x.Id)) continue;
                if (x.Id == hostId) { x.EndPoint = hostEndPoint; x.HeardDirect = now; }
                members[x.Id] = x;
            }
            foreach (ulong id in new List<ulong>(members.Keys)) if (!present.Contains(id)) members.Remove(id);
            if (state == CrossState.Joining)
            {
                state = CrossState.InRoom;
                log.Enqueue("Crossplay: you joined room " + code + ".");
            }
        }

        // ------------------------------------------------------------ envíos

        /// <summary>Pregunta en todas las redes quién tiene la sala con este ID.</summary>
        void Ask()
        {
            foreach (var a in broadcast)
                for (int i = 0; i < PortCount; i++)
                    SendTo(new IPEndPoint(a, FirstPort + i), Kind.Query, w => { w.Write((ushort)code); w.Write(nonce); });
        }

        /// <summary>
        /// Lo mismo, a cada dirección de la red de ZeroTier. Llega aunque la red tenga la difusión
        /// desactivada o el cortafuegos del que busca solo admita respuestas de a quien ha escrito.
        /// </summary>
        void AskEach()
        {
            foreach (var a in neighbours)
                SendTo(new IPEndPoint(a, FirstPort), Kind.Query, w => { w.Write((ushort)code); w.Write(nonce); });
        }

        /// <summary>Por dónde enviar a un piloto: directo si os veis; si no, a través del anfitrión.</summary>
        IPEndPoint Route(Member m) =>
            host || m.Id == hostId || (m.HearsMe && Now - m.HeardDirect < DirectFresh) ? m.EndPoint : hostEndPoint;

        void FlushReliable(Member m, double now)
        {
            int n = Math.Min(Window, m.Unacked.Count);
            for (int i = 0; i < n; i++)
            {
                var o = m.Unacked[i];
                if (o.SentAt >= 0 && now - o.SentAt < o.Wait) continue;
                if (o.SentAt >= 0) o.Wait = Math.Min(MaxResend, o.Wait * 2);
                o.SentAt = now;
                SendRoom(m, Route(m), Kind.Reliable, w => { w.Write(o.Seq); w.Write(o.Data); });
            }
        }

        void SendRoster(double now)
        {
            nextRoster = now + RosterEvery;
            // En la lista va la dirección de cada uno tal como la ve el anfitrión.
            foreach (var to in members.Values)
                SendRoom(to, to.EndPoint, Kind.Roster, w =>
                {
                    w.Write(rosterVersion);
                    w.Write((byte)order.Count);
                    foreach (ulong id in order)
                    {
                        members.TryGetValue(id, out var m);
                        w.Write(id);
                        w.Write(m == null ? myName : m.Name);
                        w.Write(m == null ? new byte[4] : m.EndPoint.Address.GetAddressBytes());
                        w.Write((ushort)(m == null ? 0 : m.EndPoint.Port));
                    }
                });
        }

        void SendBye(Member m, CrossEnd why)
        {
            for (int i = 0; i < 3; i++) SendRoom(m, m.EndPoint, Kind.Bye, w => w.Write((byte)why));
        }

        void SendRoom(Member to, IPEndPoint via, Kind kind, Action<BinaryWriter> body) =>
            SendTo(via, kind, w => { w.Write(token); w.Write(MyId); w.Write(to.Id); body(w); });

        void SendTo(IPEndPoint to, Kind kind, Action<BinaryWriter> body)
        {
            using (var ms = new MemoryStream(128))
            using (var w = new BinaryWriter(ms, Encoding.UTF8))
            {
                w.Write(Magic);
                w.Write((byte)kind);
                body(w);
                w.Flush();
                SendRaw(ms.GetBuffer(), (int)ms.Length, to);
            }
        }

        void SendRaw(byte[] data, int length, IPEndPoint to)
        {
            // Una red sin salida no es un fallo: lo que importe se repite.
            try { socket?.SendTo(data, 0, length, SocketFlags.None, to); }
            catch (SocketException) { }
            catch (ObjectDisposedException) { }
        }

        // ------------------------------------------------------------ utilidades

        void Deliver(ulong from, byte[] data) => inbox.Enqueue(new Incoming { From = from, Data = data });

        static byte[] Rest(BinaryReader r, int length) => r.ReadBytes(length - (int)r.BaseStream.Position);

        void Remove(Member m, string why)
        {
            members.Remove(m.Id);
            order.Remove(m.Id);
            rosterVersion++;
            nextRoster = 0;
            log.Enqueue("Crossplay: " + m.Name + " " + why + ".");
        }

        void Finish(CrossEnd why)
        {
            if (state == CrossState.Closed) return;
            state = CrossState.Closed;
            end = why;
            log.Enqueue("Crossplay: closed (" + why + ").");
        }

        internal static string CleanName(string name)
        {
            var sb = new StringBuilder();
            foreach (char c in name ?? "") if (!char.IsControl(c) && sb.Length < MaxName) sb.Append(c);
            string s = sb.ToString().Trim();
            return s.Length > 0 ? s : "piloto";
        }

        static uint RandomUInt()
        {
            var b = new byte[4];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(b);
            return BitConverter.ToUInt32(b, 0);
        }

        static int NewCode() => MinCode + (int)(RandomUInt() % (MaxCode - MinCode + 1));

        /// <summary>
        /// Identificador inventado para esta sala, con el formato de una cuenta individual de Steam:
        /// el resto del mod identifica así a los pilotos. No choca con los de prueba (Mp.Bots).
        /// </summary>
        static ulong NewId() => 0x0110000100000000UL | (0x40000000u + RandomUInt() % 0x3FFFFE00u);
    }
}
