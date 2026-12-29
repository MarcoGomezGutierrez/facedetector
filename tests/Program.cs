using System.Diagnostics;
using FaceDetector;

// Pruebas sin fotos de nadie: las personas son puntos al azar con un poco de ruido.
int ok = 0, bad = 0;
void Is(bool fine, string what) { if (fine) ok++; else { bad++; Console.WriteLine("  FALLA: " + what); } }
void Test(string name, Action body)
{
    int before = bad;
    try { body(); } catch (Exception e) { bad++; Console.WriteLine("  ERROR: " + e); }
    if (bad > before) Console.WriteLine("× " + name);
}
bool Throws<T>(Action a) where T : Exception { try { a(); return false; } catch (T) { return true; } }

var luck = new Random(5);
float[] Someone() { var v = new float[Faceprint.Length]; for (int i = 0; i < v.Length; i++) v[i] = (float)Math.Sqrt(-2 * Math.Log(1 - luck.NextDouble())) * (float)Math.Cos(2 * Math.PI * luck.NextDouble()); Faceprint.Normalize(v); return v; }
// Mezcla con ruido hasta que el parecido con el original sea el pedido.
float[] Like(float[] who, float likeness) { var n = Someone(); float k = MathF.Sqrt(1 - likeness * likeness); var v = who.Select((x, i) => x * likeness + n[i] * k).ToArray(); Faceprint.Normalize(v); return v; }
Face Seen(float[] who, float likeness = .8f, float eyes = 60, float turn = .1f, float sharp = 200, float light = 130) => new(.4f, .3f, .2f, .3f, .95f, eyes, turn, sharp, light, Faceprint.Pack(Like(who, likeness)));
float[] ana = Someone(), luis = Someone(), eva = Someone();
PeopleBook Filled(int each = 8)
{
    var b = new PeopleBook();
    for (int i = 0; i < each; i++) { b.Put("ana" + i, [Seen(ana)]); if (i < each - 1) b.Put("luis" + i, [Seen(luis)]); }
    b.Put("juntos", [Seen(ana), Seen(luis)]);
    b.Group();
    return b;
}

Test("El parecido se conserva al guardar cada número en un byte", () =>
{
    var a = Like(ana, .7f);
    Is(Math.Abs(Faceprint.Likeness(Faceprint.Pack(ana), Faceprint.Pack(a)) - Faceprint.Dot(ana, a)) < .01, "menos de una centésima");
    Is(Faceprint.Likeness(new sbyte[512], Faceprint.Pack(a)) == 0, "una vacía no se parece a nadie");
    Is(Math.Abs(Faceprint.Dot(Faceprint.Unpack(Faceprint.Pack(a)), Faceprint.Unpack(Faceprint.Pack(a))) - 1) < .001, "al leerla mide uno");
});
Test("Agrupa por persona", () =>
{
    var m = Filled().Members();
    Is(m.Count == 2 && m[0].Faces.Count == 9 && m[1].Faces.Count == 8, "dos personas, primero la que más sale");
    Is(m[0].Faces.All(f => f.Photo.StartsWith("ana") || f.Photo == "juntos") && m[1].Faces.All(f => f.Photo.StartsWith("luis") || f.Photo == "juntos"), "sin mezclarlas");
    Is(m.All(x => !x.Person.Named && x.Faces.All(f => !f.Confirmed)), "sin nombre y sin validar: solo propone");
});
Test("Dos caras de la misma foto nunca son la misma persona", () =>
{
    var b = new PeopleBook();
    for (int i = 0; i < 4; i++) b.Put("espejo" + i, [Seen(ana, .95f), Seen(ana, .95f)]);
    b.Group();
    Is(b.Members().All(m => m.Faces.Select(f => f.Photo).Distinct().Count() == m.Faces.Count), "ni aunque sean casi iguales");
});
Test("Una foto dudosa no une a dos personas", () =>
{
    var mix = ana.Select((x, i) => x + luis[i]).ToArray(); Faceprint.Normalize(mix);
    var b = new PeopleBook();
    for (int i = 0; i < 10; i++) { b.Put("a" + i, [Seen(ana)]); b.Put("l" + i, [Seen(luis)]); }
    b.Put("dudosa", [Seen(mix, .95f)]);
    b.Group();
    Is(b.Members().Count(m => m.Faces.Count >= 9) == 2, "siguen siendo dos");
});
Test("Un grupo de caras pequeñas no tapa a otro que sí encaja", () =>
{
    // En un plano: el pequeño se parece más, pero no llega a su límite; el grande se parece menos y sí llega al suyo.
    float[] At(double x, double y) { var v = new float[Faceprint.Length]; (v[0], v[1], v[2]) = ((float)x, (float)y, (float)Math.Sqrt(1 - x * x - y * y)); return v; }
    var me = new float[Faceprint.Length]; me[0] = 1;
    var g = Grouping.Cluster([new(me, 0, 60), new(At(.41, -.9), 1, 20), new(At(.38, .9), 2, 60)]);
    Is(g is [{ Count: 2 } two, _] && two.Order().SequenceEqual([0, 2]), "se une con el que puede");
});
Test("Las caras malas no crean personas, solo se añaden a una conocida", () =>
{
    var b = new PeopleBook();
    for (int i = 0; i < 5; i++) b.Put("e" + i, [Seen(eva, eyes: 20)]);
    b.Group();
    Is(b.Members().Count == 0, "con caras pequeñas no se forma ninguna");
    for (int i = 0; i < 5; i++) b.Put("g" + i, [Seen(eva)]);
    b.Group();
    Is(b.Members() is [{ Faces.Count: > 7 }], "con caras buenas, se suman las pequeñas");
});
Test("Las fotos nuevas van con quien ya se conoce, sin tocar lo validado", () =>
{
    var b = Filled();
    var a = b.Members()[0].Person;
    b.Rename(a, " Ana ");
    b.Confirm(b.Members()[0].Faces);
    b.Put("nueva", [Seen(ana)]);
    b.Group();
    var m = b.Members()[0];
    Is(a.Name == "Ana" && m.Person == a && m.Faces.Count == 10, "se añade a Ana");
    Is(m.Faces.Count(f => f.Confirmed) == 9 && !m.Faces.Single(f => f.Photo == "nueva").Confirmed, "la nueva queda por validar");
    Is(b.Find("ana") == a && b.Find("Luis") is null, "se encuentra por su nombre");
});
Test("Da igual analizar de una vez que en varias", () =>
{
    var all = Enumerable.Range(0, 30).Select(i => (key: "f" + i, face: Seen(i % 3 == 0 ? ana : i % 3 == 1 ? luis : eva, .68f))).ToList();
    PeopleBook once = new(), parts = new();
    foreach (var (k, f) in all) once.Put(k, [f]);
    once.Group();
    foreach (var c in all.Chunk(4)) { foreach (var (k, f) in c) parts.Put(k, [f]); parts.Group(); }
    string Say(PeopleBook b) => string.Join('|', b.Members().Select(m => string.Join(',', m.Faces.Select(f => f.Photo).Order())).Order());
    Is(Say(once) == Say(parts) && once.Members().Count == 3, "los mismos grupos");
});
Test("Un «no es» se recuerda siempre", () =>
{
    var b = Filled();
    var m = b.Members()[0];
    var wrong = m.Faces[0];
    b.Reject([wrong], m.Person);
    b.Group(); b.Group();
    Is(b.PersonOf(wrong) != m.Person && b.Members()[0].Faces.Count == 8, "no vuelve al agrupar");
    b = PeopleBook.FromBytes(b.ToBytes());
    b.Group();
    Is(b.Members().First(x => x.Person.Id == m.Person.Id).Faces.All(f => f.Photo != wrong.Photo), "ni después de cerrar");
});
Test("Rechazar todas quita a la persona", () =>
{
    var b = Filled();
    var m = b.Members()[0];
    b.Reject(m.Faces, m.Person);
    Is(b.Members().Count == 1 && b.Members()[0].Person != m.Person, "solo queda la otra");
});
Test("Una persona con varias etapas", () =>
{
    var child = Like(ana, .57f);
    var b = new PeopleBook();
    for (int i = 0; i < 12; i++) { b.Put("hoy" + i, [Seen(ana, .8f)]); b.Put("antes" + i, [Seen(child, .7f)]); b.Put("luis" + i, [Seen(luis)]); }
    b.Group();
    var m = b.Members();
    Is(m.Count == 3, $"al principio parecen distintas: {m.Count}");
    var s = b.Suggestions();
    Is(s.Count == 1 && !m.Single(x => x.Faces[0].Photo.StartsWith("luis")).Person.Equals(s[0].A), "pregunta por esas dos y no por Luis");
    if (s.Count == 0) return;
    b.Rename(s[0].A, "Ana");
    b.Merge(s[0].A, s[0].B);
    var one = b.Members()[0];
    Is(one.Person.Name == "Ana" && one.Faces.Count == 24 && b.Suggestions().Count == 0, "al unirlas salen las fotos de las dos épocas");
    b.Put("otra", [Seen(child, .8f)]);
    b.Group();
    Is(b.Members()[0].Faces.Count == 25, "una foto nueva de pequeña también se reconoce");
    var alone = b.Separate(b.Members()[0].Faces.First(f => f.Photo == "antes0").Look);
    Is(alone is not null && b.Members().Count == 3 && b.Suggestions().Count == 0, "se pueden separar y no vuelve a preguntar");
    Is(b.Separate(b.Members().First(x => x.Person.Name == "Ana").Faces[0].Look) is null, "la última etapa no se puede quitar");
});
Test("Decir que son distintas también se recuerda", () =>
{
    var child = Like(ana, .57f);
    var b = new PeopleBook();
    for (int i = 0; i < 12; i++) { b.Put("hoy" + i, [Seen(ana, .8f)]); b.Put("antes" + i, [Seen(child, .7f)]); }
    b.Group();
    Is(b.Suggestions().Count == 1, "primero pregunta");
    foreach (var s in b.Suggestions()) b.Differ(s.A, s.B);
    Is(b.Suggestions().Count == 0 && PeopleBook.FromBytes(b.ToBytes()).Suggestions().Count == 0, "no se repite la pregunta");
});
Test("Quienes salen juntos no se proponen como la misma persona", () =>
{
    var sister = Like(ana, .75f);
    var b = new PeopleBook();
    for (int i = 0; i < 10; i++) b.Put("juntas" + i, [Seen(ana, .9f), Seen(sister, .9f)]);
    b.Group();
    Is(b.Suggestions().Count == 0, "son dos hermanas");
});
Test("Pasar una cara a otra persona", () =>
{
    var b = Filled();
    var (a, l) = (b.Members()[0], b.Members()[1]);
    b.Assign([a.Faces[0]], l.Person);
    Is(b.PersonOf(a.Faces[0]) == l.Person && a.Faces[0].Confirmed && b.Members()[0].Faces.Count + b.Members()[1].Faces.Count == 17, "cambia de persona y queda validada");
    b.Group();
    Is(b.PersonOf(a.Faces[0]) == l.Person, "y no vuelve");
    var e = b.Assign([a.Faces[1]], " Eva ");
    b.Group();
    Is(e.Name == "Eva" && b.PersonOf(a.Faces[1]) == e && b.Members().Count == 3 && PeopleBook.FromBytes(b.ToBytes()).Find("eva") is not null, "o a alguien nuevo");
});
Test("La foto de perfil es la mejor, o la que se elija", () =>
{
    var b = new PeopleBook();
    for (int i = 0; i < 6; i++) b.Put("p" + i, [i == 3 ? Seen(ana, .9f, 90, .02f, 400) : Seen(ana, .9f, 40, .3f, 60, 40)]);
    b.Group();
    var m = b.Members()[0];
    Is(b.CoverOf(m)?.Photo == "p3", "grande, nítida, de frente y con luz");
    b.SetCover(m.Person, m.Faces.First(f => f.Photo == "p5"));
    Is(b.CoverOf(m)?.Photo == "p5", "manda la elegida");
    var again = PeopleBook.FromBytes(b.ToBytes());
    Is(again.CoverOf(again.Members()[0])?.Photo == "p5", "y se guarda");
    b.Reject([m.Faces.First(f => f.Photo == "p5")], m.Person);
    Is(b.CoverOf(b.Members()[0])?.Photo == "p3", "si deja de ser suya, vuelve la mejor");
});
Test("La misma foto con otra clave conserva lo que se dijo", () =>
{
    var b = Filled();
    var m = b.Members()[0];
    b.Rename(m.Person, "Ana"); b.Confirm(m.Faces);
    b.Put("cambiada de fecha", [m.Faces[0].Face]);
    Is(b.FacesIn("cambiada de fecha") is [{ Confirmed: true } x] && b.PersonOf(x)?.Name == "Ana", "sigue siendo Ana, validada");
    b.Put("cambiada de fecha", []);
    Is(b.FacesIn("cambiada de fecha").Count == 1, "anotarla dos veces no borra nada");
});
Test("Solo se enseñan las fotos que están", () =>
{
    var b = Filled();
    Is(b.Members(k => k.StartsWith("ana")) is [{ Faces.Count: 8 }], "las demás se recuerdan, pero no salen");
    Is(b.Members().Count == 2, "y vuelven cuando están");
});
Test("Deshacer lo deja como estaba", () =>
{
    var b = Filled();
    b.Rename(b.Members()[0].Person, "Ana");
    var before = b.ToBytes();
    var undo = b.Remember();
    b.Merge(b.Members()[0].Person, b.Members()[1].Person);
    b.Reject(b.Members()[0].Faces.Take(3), b.Members()[0].Person);
    b.Hide(b.Members()[0].Person, true);
    Is(!b.ToBytes().SequenceEqual(before), "algo ha cambiado");
    undo();
    Is(b.Members().Count == 2 && b.Members()[0].Person.Name == "Ana" && !b.Members()[0].Person.Hidden && b.Members()[0].Faces.Count == 9, "vuelve todo");
});
Test("Se puede señalar a mano a quien no se ha encontrado", () =>
{
    Face Drawn(float x, float[]? who = null) => new(x, .1f, .1f, .1f, 0, 0, 1, 0, 0, who is null ? new sbyte[Faceprint.Length] : Faceprint.Pack(Like(who, .8f)));
    var b = Filled();
    b.Put("vacía", []);
    var a = b.Members()[0].Person; b.Rename(a, "Ana");
    Is(b.Add("sin mirar", Drawn(0)) is null, "solo en una foto ya mirada");
    var undo = b.Remember();
    var back = b.Add("vacía", Drawn(.7f))!; b.Assign([back], a);
    Is(back.Confirmed && b.PersonOf(back) == a && b.Members()[0].Faces.Count == 10, "de espaldas también cuenta");
    Is(b.Members()[0].Faces.Select(f => f.Look).Distinct().Count() == 1, "sin crear otra época");
    Is(ReferenceEquals(b.Add("vacía", Drawn(.71f)), back), "el mismo sitio no se repite");
    b.Put("nueva", [Seen(ana)]); b.Group();
    Is(b.PersonOf(b.FacesIn("nueva")[0]) == a && b.PersonOf(back) == a, "al agrupar sigue y no estorba para reconocer a Ana");
    var again = PeopleBook.FromBytes(b.ToBytes());
    Is(again.FacesIn("vacía") is [{ Confirmed: true, Face: { ByHand: true, Blank: true } }], "se guarda");
    b.Copy("vacía", "otra fecha");
    Is(b.FacesIn("otra fecha") is [{ Confirmed: true } c] && b.PersonOf(c) == a, "y sigue al cambiar la fecha de la foto");
    undo();
    Is(b.FacesIn("vacía").Count == 0 && b.Members()[0].Faces.Count(f => f.Photo != "nueva" && f.Photo != "otra fecha") == 9 && PeopleBook.FromBytes(b.ToBytes()).Members().Count == 2, "se puede deshacer");

    var luisa = b.Assign([b.Add("vacía", Drawn(.2f))!], "Luisa");
    b.Assign([b.Add("ana0", Drawn(.7f))!], luisa);
    Is(b.Members().Single(m => m.Person == luisa).Faces is { Count: 2 } two && two.Select(f => f.Look).Distinct().Count() == 1, "alguien nuevo, solo señalado a mano");
    b.Group(); _ = b.Suggestions(); b.CoverOf(b.Members().Single(m => m.Person == luisa));
    Is(b.Find("Luisa") == luisa && PeopleBook.FromBytes(b.ToBytes()).Find("Luisa") is not null, "no se pierde al agrupar");
    var before = b.Remember();
    b.Remove(b.FacesIn("ana0")[0]); Is(b.FacesIn("ana0").Count == 2, "una cara encontrada no se quita");
    foreach (var m in b.Members().Single(m => m.Person == luisa).Faces) b.Remove(m);
    Is(b.Find("Luisa") is null && b.FacesIn("ana0").Count == 1, "al quitar sus recuadros desaparece");
    before(); Is(b.Members().Single(m => m.Person == luisa).Faces.Count == 2, "y vuelve al deshacer");
    var real = b.Assign([b.Add("luis0", Drawn(.7f, eva))!], "Eva");
    b.Put("eva", [Seen(eva)]); b.Group();
    Is(b.PersonOf(b.FacesIn("eva")[0]) == real, "si se le ve la cara, sirve para encontrarla en otras fotos");
});
Test("Deshacer con fotos miradas después no falla", () =>
{
    var b = Filled();
    var undo = b.Remember();
    var x = b.Assign([b.Members()[0].Faces[0]], "Otra");
    b.Put("después", [Seen(ana)]); b.Assign([b.FacesIn("después")[0]], x);
    undo();
    Is(b.Members().Count == 2 && b.PersonOf(b.FacesIn("después")[0]) is null, "queda sin persona");
});
Test("Cancelar al agrupar no deja nada a medias", () =>
{
    var b = new PeopleBook();
    for (int i = 0; i < 20; i++) b.Put("a" + i, [Seen(ana)]);
    var stop = new CancellationTokenSource();
    Is(Throws<OperationCanceledException>(() => b.Group(stop.Token, (d, _) => { if (d > 5) stop.Cancel(); })), "se cancela");
    Is(b.Members().Count == 0, "sin grupos a medias");
    b.Group();
    Is(b.Members() is [{ Faces.Count: 20 }], "y se puede repetir");
});
Test("Se guarda cifrado y se nota si está dañado", () =>
{
    var dir = Directory.CreateTempSubdirectory("facedetector").FullName;
    try
    {
        var file = Path.Combine(dir, "sub", "personas.bin");
        var b = Filled();
        b.Rename(b.Members()[0].Person, "Nombre secreto");
        Vault.Save(file, b.ToBytes());
        var raw = File.ReadAllBytes(file);
        Is(raw.AsSpan().IndexOf("Nombre secreto"u8) < 0, "el nombre no se puede leer en el archivo");
        var again = PeopleBook.FromBytes(Vault.Load(file));
        Is(again.ToBytes().SequenceEqual(b.ToBytes()) && again.Members()[0].Person.Name == "Nombre secreto", "al abrirlo está todo");
        Vault.Save(file, b.ToBytes());
        Is(File.Exists(file + ".old") && !File.Exists(file + ".new") && Vault.Load(file + ".old").Length > 0, "conserva el anterior y no deja restos");
        raw[^5] ^= 1;
        File.WriteAllBytes(file, raw);
        Is(Throws<InvalidDataException>(() => Vault.Load(file)), "un solo bit cambiado se detecta");
        File.WriteAllBytes(file, raw[..40]);
        Is(Throws<InvalidDataException>(() => Vault.Load(file)), "un archivo cortado también");
        File.WriteAllBytes(file, []);
        Is(Throws<InvalidDataException>(() => Vault.Load(file)), "y uno vacío");
        Is(Throws<InvalidDataException>(() => PeopleBook.FromBytes(b.ToBytes()[..500])), "un contenido incompleto no se da por bueno");
    }
    finally { Directory.Delete(dir, true); }
});
Test("La cara se endereza aunque esté girada", () =>
{
    float[] k = [38.2946f, 51.6963f, 73.5318f, 51.5014f, 56.0252f, 71.7366f, 41.5493f, 92.3655f, 70.7299f, 92.2041f];
    var (a, b, _, _, _, _) = FaceEngine.Align(k);
    Is(Math.Abs(a - 1) < .001 && Math.Abs(b) < .001, "en su sitio no cambia");
    var turned = new float[10];
    for (int i = 0; i < 5; i++) (turned[i * 2], turned[i * 2 + 1]) = (-k[i * 2 + 1] * 3 + 500, k[i * 2] * 3 + 20);
    (a, b, _, _, _, _) = FaceEngine.Align(turned);
    Is(Math.Abs(a) < .001 && Math.Abs(b - 3) < .001, "un cuarto de vuelta y el triple de grande");
});
Test("Los modelos funcionan en este equipo, con gráfica y sin ella", () =>
{
    var noise = new byte[640 * 480 * 3];
    luck.NextBytes(noise);
    foreach (bool gpu in new[] { true, false })
    {
        var w = Stopwatch.StartNew();
        using var e = new FaceEngine(gpu);
        Is(e.Analyze(new(noise, 640, 480)).Count == 0 && e.Analyze(new(new byte[640 * 480 * 3], 640, 480)).Count == 0, "no ve caras donde no hay");
        Is(e.Mark(new(noise, 640, 480), .5f, .5f, .2f, .2f) is { ByHand: true, Blank: true, X: .5f } && e.Mark(new(noise, 640, 480), .99f, .99f, .5f, .5f).Blank && e.Mark(new([], 0, 0), 0, 0, 1, 1).Blank, "señalar donde no hay cara solo guarda el sitio");
        Is(e.Analyze(new([], 0, 0)).Count == 0 && e.Analyze(new(new byte[30], 640, 480)).Count == 0, "una imagen incompleta no falla");
        Console.WriteLine($"  {(e.Gpu ? "gráfica" : "procesador")}: {w.ElapsedMilliseconds} ms en preparar y mirar dos fotos");
    }
});
Test("Agrupar muchas caras es rápido", () =>
{
    var who = Enumerable.Range(0, 60).Select(_ => Someone()).ToList();
    var items = Enumerable.Range(0, 4000).Select(i => new Grouping.Item(Like(who[i % 60], .75f), i, 60)).ToList();
    var w = Stopwatch.StartNew();
    var g = Grouping.Cluster(items);
    Is(g.Count(x => x.Count > 40) == 60 && g.Where(x => x.Count > 40).All(x => x.Select(i => i % 60).Distinct().Count() == 1), "60 personas sin mezclar");
    Console.WriteLine($"  4000 caras en {w.ElapsedMilliseconds} ms");
    Is(w.Elapsed.TotalSeconds < 30, "en menos de medio minuto");
});

Console.WriteLine($"{ok} comprobaciones correctas, {bad} fallos");
return bad == 0 ? 0 : 1;
