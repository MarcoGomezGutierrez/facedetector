using System.Text;
namespace FaceDetector;

/// <summary>Alguien que sale en las fotos. Sin nombre hasta que se le pone.</summary>
public sealed class Person
{
    public int Id { get; init; }
    public string Name { get; internal set; } = "";
    /// <summary>No interesa: no se enseña ni se propone, pero se recuerda para no volver a preguntar.</summary>
    public bool Hidden { get; internal set; }
    /// <summary>Foto de perfil elegida a mano. Sin valor, la mejor.</summary>
    internal FaceMark? Cover { get; set; }
    public bool Named => Name.Length > 0;
}

/// <summary>Una cara de una foto y lo que se ha dicho de ella.</summary>
public sealed class FaceMark
{
    /// <summary>La foto, con la clave que le dio la aplicación.</summary>
    public required string Photo { get; init; }
    public required Face Face { get; init; }
    /// <summary>Aspecto al que pertenece. Una persona puede tener varios: de pequeña, con barba… 0 si no se sabe.</summary>
    public int Look { get; internal set; }
    /// <summary>Alguien ha dicho que es esa persona. Si no, solo es una propuesta.</summary>
    public bool Confirmed { get; internal set; }
    /// <summary>Personas que se ha dicho que no es.</summary>
    internal HashSet<int>? Not;
}

public sealed record Member(Person Person, IReadOnlyList<FaceMark> Faces);
public sealed record Suggestion(Person A, Person B, float Likeness);

/// <summary>
/// Las personas de una colección de fotos: quién es cada cara, qué se ha validado y qué se ha descartado.
/// No guarda ninguna imagen. Se puede usar desde varios hilos.
/// </summary>
public sealed class PeopleBook
{
    const float NearLook = .38f, NearSmall = .45f, NearWeak = .5f, Same = .5f, Equal = .999f;
    readonly Lock gate = new();
    readonly Dictionary<string, List<FaceMark>> photos = [];
    readonly Dictionary<int, int> looks = []; // aspecto → persona
    readonly Dictionary<int, Person> people = [];
    readonly HashSet<(int, int)> different = [];
    int last;

    public int PhotoCount { get { lock (gate) return photos.Count; } }
    public int FaceCount { get { lock (gate) return photos.Values.Sum(l => l.Count); } }
    public bool Has(string photo) { lock (gate) return photos.ContainsKey(photo); }

    /// <summary>Anota las caras de una foto. Si ya estaba en otra copia idéntica, hereda lo que se dijo de ellas.</summary>
    public void Put(string photo, IReadOnlyList<Face> faces)
    {
        lock (gate)
        {
            if (photos.ContainsKey(photo)) return;
            var known = looks.Count == 0 ? [] : photos.Values.SelectMany(l => l).Where(m => m.Look != 0 || m.Not is not null).ToList();
            photos[photo] = [.. faces.Select(f =>
            {
                var m = new FaceMark { Photo = photo, Face = f };
                if (known.Find(k => Faceprint.Likeness(k.Face.Print, f.Print) >= Equal) is { } twin) (m.Look, m.Confirmed, m.Not) = (twin.Look, twin.Confirmed, twin.Not is { } not ? [.. not] : null);
                return m;
            })];
        }
    }

    /// <summary>Añade a alguien señalado a mano en una foto ya mirada. Si en ese sitio ya había una cara, es esa.</summary>
    public FaceMark? Add(string photo, Face face)
    {
        lock (gate)
        {
            if (!photos.TryGetValue(photo, out var l)) return null;
            if (l.MaxBy(m => Face.Overlap(m.Face, face)) is { } same && Face.Overlap(same.Face, face) >= .4f) return same;
            var mark = new FaceMark { Photo = photo, Face = face };
            l.Add(mark);
            return mark;
        }
    }

    /// <summary>Quita un recuadro señalado a mano. Las caras encontradas se quedan: volverían a salir.</summary>
    public void Remove(FaceMark m)
    {
        lock (gate)
        {
            if (!m.Face.ByHand || !photos.TryGetValue(m.Photo, out var l) || !l.Remove(m)) return;
            foreach (var p in people.Values) if (p.Cover == m) p.Cover = null;
            Prune();
        }
    }

    /// <summary>La foto ha cambiado por dentro, por ejemplo su fecha, y se ve igual: conserva sus caras con la clave nueva.</summary>
    public void Copy(string from, string to)
    {
        lock (gate)
            if (photos.TryGetValue(from, out var l) && !photos.ContainsKey(to))
                photos[to] = [.. l.Select(m => new FaceMark { Photo = to, Face = m.Face, Look = m.Look, Confirmed = m.Confirmed, Not = m.Not is { } n ? [.. n] : null })];
    }

    public void Clear() { lock (gate) { photos.Clear(); looks.Clear(); people.Clear(); different.Clear(); } }

    // ───────── Consultar ─────────

    public Person? PersonOf(FaceMark m) { lock (gate) return Of(m); }
    Person? Of(FaceMark m) => m.Look != 0 && looks.TryGetValue(m.Look, out int p) ? people[p] : null;
    public IReadOnlyList<FaceMark> FacesIn(string photo) { lock (gate) return photos.TryGetValue(photo, out var l) ? [.. l] : []; }
    public Person? Find(string name) { lock (gate) return people.Values.FirstOrDefault(p => p.Named && string.Equals(p.Name, name.Trim(), StringComparison.CurrentCultureIgnoreCase)); }

    /// <summary>Cada persona con sus caras, de la que más sale a la que menos.</summary>
    /// <param name="there">Qué fotos están ahora. Las demás se recuerdan, pero no se devuelven.</param>
    public IReadOnlyList<Member> Members(Func<string, bool>? there = null)
    {
        lock (gate)
            return [.. photos.Where(p => there?.Invoke(p.Key) ?? true).SelectMany(p => p.Value).Where(m => m.Look != 0).GroupBy(m => looks[m.Look])
                .Select(g => new Member(people[g.Key], [.. g])).OrderByDescending(m => m.Faces.Count).ThenBy(m => m.Person.Id)];
    }

    /// <summary>La foto de perfil: la elegida o, si no, una nítida, de frente, con buena luz y que se le parezca.</summary>
    public FaceMark? CoverOf(Member m)
    {
        lock (gate)
        {
            if (m.Person.Cover is { } chosen && m.Faces.Contains(chosen)) return chosen;
            if (m.Faces.Count == 0) return null;
            var center = Center(m.Faces);
            return m.Faces.MaxBy(f => Faceprint.Dot(center, Faceprint.Unpack(f.Face.Print)) * 2 + Math.Min(f.Face.Eyes, 90) / 90 + Math.Min(f.Face.Sharp, 400) / 400
                - f.Face.Turn * 2 - Math.Abs(f.Face.Light - 130) / 130 + (photos[f.Photo].Count == 1 ? .3f : 0) + (f.Confirmed ? .2f : 0));
        }
    }

    static float[] Center(IEnumerable<FaceMark> faces)
    {
        var c = new float[Faceprint.Length];
        foreach (var f in faces) { var v = Faceprint.Unpack(f.Face.Print); for (int i = 0; i < c.Length; i++) c[i] += v[i]; }
        Faceprint.Normalize(c);
        return c;
    }

    // ───────── Agrupar ─────────

    sealed class Known(int id, int person)
    {
        public readonly int Id = id, Person = person;
        public readonly float[] Sum = new float[Faceprint.Length];
        public int Count;
        public readonly HashSet<string> Photos = [];
        public void Add(FaceMark m, float[] v) { if (m.Face.Blank) return; for (int i = 0; i < Sum.Length; i++) Sum[i] += v[i]; Count++; Photos.Add(m.Photo); }
        /// <summary>Parecido medio con todas sus caras, o con su cara media, que es mayor.</summary>
        public float Average(float[] v) => Faceprint.Dot(Sum, v) / Count;
        public float Middle(float[] v) => Faceprint.Dot(Sum, v) / MathF.Sqrt(Faceprint.Dot(Sum, Sum));
    }

    List<Known> Looks(HashSet<int>? only = null)
    {
        var all = looks.Where(l => only?.Contains(l.Key) ?? true).ToDictionary(l => l.Key, l => new Known(l.Key, l.Value));
        foreach (var m in photos.Values.SelectMany(l => l)) if (all.TryGetValue(m.Look, out var k)) k.Add(m, Faceprint.Unpack(m.Face.Print));
        return [.. all.Values.Where(k => k.Count > 0)];
    }

    /// <summary>Aspectos de personas de las que ya se ha dicho algo. Los demás grupos solo son una propuesta y se pueden rehacer.</summary>
    HashSet<int> Settled()
    {
        var known = people.Values.Where(p => p.Named || p.Hidden || p.Cover is not null).Select(p => p.Id).ToHashSet();
        foreach (var (a, b) in different) { known.Add(a); known.Add(b); }
        known.UnionWith(looks.Values.CountBy(p => p).Where(c => c.Value > 1).Select(c => c.Key));
        foreach (var m in photos.Values.SelectMany(l => l))
        {
            if (m.Not is not null) known.UnionWith(m.Not);
            if (m.Confirmed && Of(m) is { } p) known.Add(p.Id);
        }
        return [.. looks.Where(l => known.Contains(l.Value)).Select(l => l.Key)];
    }

    /// <summary>
    /// Reparte las caras: primero entre las personas de las que ya se ha dicho algo y, con el resto, forma grupos sin nombre.
    /// No cambia nada de lo validado. El resultado es el mismo si las fotos se añaden de una vez o en varias.
    /// </summary>
    public void Group(CancellationToken ct = default, Action<int, int>? progress = null)
    {
        lock (gate)
        {
            var settled = Settled();
            var known = Looks(settled);
            var free = photos.Values.SelectMany(l => l).Where(m => !settled.Contains(m.Look)).Select(m => (m, v: Faceprint.Unpack(m.Face.Print))).ToList();
            var rest = new List<(FaceMark m, float[] v)>();
            var chosen = new List<(FaceMark m, int look)>(); // se anota al final: si se cancela, no queda a medias
            foreach (var (m, v) in free.Where(f => f.m.Face.Good))
            {
                ct.ThrowIfCancellationRequested();
                if (Nearest(m, k => k.Average(v)) is var (k, like) && like >= (m.Face.Eyes < Grouping.SmallEyes ? NearSmall : NearLook)) { k.Add(m, v); chosen.Add((m, k.Id)); }
                else rest.Add((m, v));
            }
            var number = new Dictionary<string, int>();
            var items = rest.Select(r => new Grouping.Item(r.v, number.TryGetValue(r.m.Photo, out int n) ? n : number[r.m.Photo] = number.Count, r.m.Face.Eyes)).ToList();
            var fresh = new List<(int look, Person person)>();
            foreach (var g in Grouping.Cluster(items, ct, progress).Where(g => g.Count > 1))
            {
                var (look, person) = (++last, new Person { Id = ++last });
                fresh.Add((look, person));
                var k = new Known(look, person.Id);
                foreach (int i in g) { k.Add(rest[i].m, rest[i].v); chosen.Add((rest[i].m, look)); }
                known.Add(k);
            }
            foreach (var (m, v) in free.Where(f => !f.m.Face.Good))
            {
                ct.ThrowIfCancellationRequested();
                if (Nearest(m, k => k.Count < 3 ? 0 : k.Middle(v)) is var (k, like) && like >= NearWeak) { k.Photos.Add(m.Photo); chosen.Add((m, k.Id)); }
            }
            foreach (var (m, _) in free) m.Look = 0;
            foreach (var (look, person) in fresh) { people[person.Id] = person; looks[look] = person.Id; }
            foreach (var (m, look) in chosen) m.Look = look;
            Prune();

            (Known, float)? Nearest(FaceMark m, Func<Known, float> like)
            {
                Known? best = null;
                float top = 0;
                foreach (var k in known) if (like(k) is var s && s > top && m.Not?.Contains(k.Person) != true && !k.Photos.Contains(m.Photo)) (best, top) = (k, s);
                return best is null ? null : (best, top);
            }
        }
    }

    /// <summary>Parejas que pueden ser la misma persona en otra época, de la más parecida a la menos. Solo propone: une quien lo sabe.</summary>
    public IReadOnlyList<Suggestion> Suggestions(int most = 20)
    {
        lock (gate)
        {
            var all = Looks().Where(k => k.Count >= 5 && !people[k.Person].Hidden).Select(k => { var c = (float[])k.Sum.Clone(); Faceprint.Normalize(c); return (k, c); }).ToList();
            var no = photos.Values.SelectMany(l => l).Where(m => m.Look != 0 && m.Not is not null).SelectMany(m => m.Not!.Select(p => (m.Look, p))).CountBy(x => x).ToDictionary();
            var found = new Dictionary<(int, int), float>();
            for (int i = 0; i < all.Count; i++)
                for (int j = 0; j < i; j++)
                {
                    var (a, b) = (all[i].k, all[j].k);
                    var pair = Pair(a.Person, b.Person);
                    if (a.Person == b.Person || different.Contains(pair)) continue;
                    float s = Faceprint.Dot(all[i].c, all[j].c);
                    if (s < Same || found.GetValueOrDefault(pair) >= s) continue;
                    if (a.Photos.Count(b.Photos.Contains) > 1) continue; // salen juntos: son dos
                    if (no.GetValueOrDefault((a.Id, b.Person)) * 2 >= a.Count || no.GetValueOrDefault((b.Id, a.Person)) * 2 >= b.Count) continue; // ya se ha dicho que no
                    found[pair] = s;
                }
            return [.. found.OrderByDescending(f => f.Value).Take(most).Select(f => new Suggestion(people[f.Key.Item1], people[f.Key.Item2], f.Value))];
        }
    }

    static (int, int) Pair(int a, int b) => (Math.Min(a, b), Math.Max(a, b));

    // ───────── Lo que dice la persona que usa la aplicación ─────────

    public void Rename(Person p, string name) { lock (gate) p.Name = name.Trim(); }
    public void Hide(Person p, bool hidden) { lock (gate) p.Hidden = hidden; }
    public void SetCover(Person p, FaceMark? face) { lock (gate) p.Cover = face; }
    public void Confirm(IEnumerable<FaceMark> faces) { lock (gate) foreach (var m in faces) if (m.Look != 0) m.Confirmed = true; }

    /// <summary>No son esa persona. No se le volverán a proponer.</summary>
    public void Reject(IEnumerable<FaceMark> faces, Person p)
    {
        lock (gate)
        {
            foreach (var m in faces)
            {
                if (Of(m) != p) continue;
                (m.Look, m.Confirmed) = (0, false);
                (m.Not ??= []).Add(p.Id);
                if (p.Cover == m) p.Cover = null;
            }
            Prune();
        }
    }

    /// <summary>Pasa esas caras a otra persona, ya validadas.</summary>
    public void Assign(IEnumerable<FaceMark> faces, Person to)
    {
        lock (gate)
        {
            foreach (var m in faces)
            {
                if (Of(m) is { } from && from != to) { (m.Not ??= []).Add(from.Id); if (from.Cover == m) from.Cover = null; }
                if (Of(m) != to)
                {
                    var v = Faceprint.Unpack(m.Face.Print);
                    m.Look = Looks().Where(k => k.Person == to.Id).MaxBy(k => k.Middle(v))?.Id ?? LookOf(to) ?? NewLook(to);
                }
                m.Not?.Remove(to.Id);
                m.Confirmed = true;
            }
            Prune();
        }
    }

    /// <summary>Pasa esas caras a alguien nuevo, ya validadas.</summary>
    public Person Assign(IEnumerable<FaceMark> faces, string name)
    {
        lock (gate)
        {
            var p = new Person { Id = ++last, Name = name.Trim() };
            Assign(faces, p);
            return p;
        }
    }

    /// <summary>Quien solo está señalado a mano tiene un aspecto, pero ninguna cara con la que comparar.</summary>
    int? LookOf(Person p) => looks.Where(l => l.Value == p.Id).Select(l => (int?)l.Key).FirstOrDefault();
    int NewLook(Person p) { people[p.Id] = p; looks[++last] = p.Id; return last; }

    /// <summary>Son la misma persona. Cada una conserva su aspecto, así que se pueden volver a separar.</summary>
    public void Merge(Person into, Person from)
    {
        lock (gate)
        {
            if (into == from) return;
            foreach (int l in looks.Where(l => l.Value == from.Id).Select(l => l.Key).ToList()) looks[l] = into.Id;
            foreach (var m in photos.Values.SelectMany(l => l)) if (m.Not?.Contains(from.Id) == true) { if (Of(m) == into) m.Not.Remove(from.Id); else m.Not.Add(into.Id); }
            foreach (var d in different.Where(d => d.Item1 == from.Id || d.Item2 == from.Id).ToList())
            {
                different.Remove(d);
                int other = d.Item1 == from.Id ? d.Item2 : d.Item1;
                if (other != into.Id) different.Add(Pair(into.Id, other));
            }
            if (!into.Named) into.Name = from.Name;
            into.Cover ??= from.Cover;
            into.Hidden &= from.Hidden;
            people.Remove(from.Id);
        }
    }

    /// <summary>Son personas distintas: no se vuelve a preguntar.</summary>
    public void Differ(Person a, Person b) { lock (gate) different.Add(Pair(a.Id, b.Id)); }

    /// <summary>Saca un aspecto de una persona y lo deja como alguien sin nombre.</summary>
    public Person? Separate(int look)
    {
        lock (gate)
        {
            if (!looks.TryGetValue(look, out int from) || looks.Values.Count(p => p == from) < 2) return null;
            var p = people[++last] = new Person { Id = last };
            looks[look] = p.Id;
            different.Add(Pair(from, p.Id));
            if (people[from].Cover?.Look == look) people[from].Cover = null;
            return p;
        }
    }

    /// <summary>Quita a quien se ha quedado sin ninguna cara.</summary>
    void Prune()
    {
        var used = photos.Values.SelectMany(l => l).Where(m => m.Look != 0).Select(m => m.Look).ToHashSet();
        foreach (int l in looks.Keys.Where(l => !used.Contains(l)).ToList()) looks.Remove(l);
        foreach (int p in people.Keys.Where(p => !looks.ContainsValue(p)).ToList()) people.Remove(p);
    }

    /// <summary>Recuerda cómo está todo. Al llamar a lo que devuelve, vuelve a estar igual.</summary>
    public Action Remember()
    {
        lock (gate)
        {
            var all = photos.ToDictionary(p => p.Key, p => p.Value.ToList()); // también los recuadros puestos o quitados a mano
            var marks = photos.Values.SelectMany(l => l).Select(m => (m, m.Look, m.Confirmed, Not: m.Not is { } n ? new HashSet<int>(n) : null)).ToList();
            var who = people.Values.Select(p => (p, p.Name, p.Hidden, p.Cover)).ToList();
            var (l, d) = (looks.ToList(), different.ToList());
            return () =>
            {
                lock (gate)
                {
                    foreach (var (m, look, ok, not) in marks) (m.Look, m.Confirmed, m.Not) = (look, ok, not);
                    people.Clear(); looks.Clear(); different.Clear();
                    foreach (var (p, name, hidden, cover) in who) { (p.Name, p.Hidden, p.Cover) = (name, hidden, cover); people[p.Id] = p; }
                    foreach (var (k, v) in l) looks[k] = v;
                    different.UnionWith(d);
                    foreach (var (k, was) in all) if (photos.ContainsKey(k)) photos[k] = [.. was];
                    // Una foto mirada después puede ser de alguien que entonces no estaba.
                    foreach (var m in photos.Values.SelectMany(x => x)) if (m.Look != 0 && !looks.ContainsKey(m.Look)) (m.Look, m.Confirmed) = (0, false);
                }
            };
        }
    }

    // ───────── Guardar ─────────

    const int Version = 1;

    public byte[] ToBytes()
    {
        lock (gate)
        {
            var s = new MemoryStream();
            using var w = new BinaryWriter(s, Encoding.UTF8);
            w.Write(Version); w.Write(Faceprint.Model); w.Write(last);
            w.Write(photos.Count);
            foreach (var (key, marks) in photos)
            {
                w.Write(key); w.Write(marks.Count);
                foreach (var m in marks)
                {
                    var f = m.Face;
                    foreach (float x in new[] { f.X, f.Y, f.W, f.H, f.Score, f.Eyes, f.Turn, f.Sharp, f.Light }) w.Write(x);
                    w.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes<sbyte>(f.Print));
                    w.Write(m.Look); w.Write(m.Confirmed);
                    w.Write(m.Not?.Count ?? 0);
                    foreach (int p in m.Not ?? []) w.Write(p);
                }
            }
            w.Write(looks.Count);
            foreach (var (l, p) in looks) { w.Write(l); w.Write(p); }
            w.Write(people.Count);
            foreach (var p in people.Values)
            {
                w.Write(p.Id); w.Write(p.Name); w.Write(p.Hidden);
                w.Write(p.Cover?.Photo ?? ""); w.Write(p.Cover is { } c ? photos[c.Photo].IndexOf(c) : -1);
            }
            w.Write(different.Count);
            foreach (var (a, b) in different) { w.Write(a); w.Write(b); }
            w.Flush();
            return s.ToArray();
        }
    }

    /// <exception cref="InvalidDataException">El contenido no es válido o es de una versión posterior.</exception>
    public static PeopleBook FromBytes(byte[] data)
    {
        try
        {
            using var r = new BinaryReader(new MemoryStream(data), Encoding.UTF8);
            if (r.ReadInt32() != Version || r.ReadString() != Faceprint.Model) throw new InvalidDataException("Es de otra versión.");
            var b = new PeopleBook { last = r.ReadInt32() };
            for (int n = r.ReadInt32(); n > 0; n--)
            {
                var key = r.ReadString();
                var marks = new List<FaceMark>();
                for (int k = r.ReadInt32(); k > 0; k--)
                {
                    float F() => r.ReadSingle();
                    var (x, y, w, h, score, eyes, turn, sharp, light) = (F(), F(), F(), F(), F(), F(), F(), F(), F());
                    var print = new sbyte[Faceprint.Length];
                    r.BaseStream.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(print.AsSpan()));
                    var m = new FaceMark { Photo = key, Face = new(x, y, w, h, score, eyes, turn, sharp, light, print), Look = r.ReadInt32(), Confirmed = r.ReadBoolean() };
                    for (int c = r.ReadInt32(); c > 0; c--) (m.Not ??= []).Add(r.ReadInt32());
                    marks.Add(m);
                }
                b.photos[key] = marks;
            }
            for (int n = r.ReadInt32(); n > 0; n--) b.looks[r.ReadInt32()] = r.ReadInt32();
            for (int n = r.ReadInt32(); n > 0; n--)
            {
                var p = new Person { Id = r.ReadInt32(), Name = r.ReadString(), Hidden = r.ReadBoolean() };
                var (photo, at) = (r.ReadString(), r.ReadInt32());
                if (at >= 0) p.Cover = b.photos[photo][at];
                b.people[p.Id] = p;
            }
            for (int n = r.ReadInt32(); n > 0; n--) b.different.Add((r.ReadInt32(), r.ReadInt32()));
            if (b.looks.Values.Any(p => !b.people.ContainsKey(p)) || b.photos.Values.Any(l => l.Any(m => m.Look != 0 && !b.looks.ContainsKey(m.Look)))) throw new InvalidDataException("Está incompleto.");
            return b;
        }
        catch (Exception e) when (e is EndOfStreamException or ArgumentException or KeyNotFoundException or OverflowException or OutOfMemoryException) { throw new InvalidDataException("No se puede leer.", e); }
    }
}
