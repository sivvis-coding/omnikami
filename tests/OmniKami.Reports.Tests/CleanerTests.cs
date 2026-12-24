namespace OmniKami.Reports.Tests;

public class CleanerTests
{
    private readonly Cleaner _cleaner = new("lucia", "ALLY-DE-LUCIA", @"C:\Users\lucia");

    [Theory]
    // paths: of them, only the file
    [InlineData(@"No se abre C:\Users\lucia\AppData\Local\Juego\config.xml al guardar", "No se abre config.xml al guardar")]
    [InlineData(@"Access to the path 'D:\Mis juegos\El juego\mods\dinput8.dll' is denied.", "Access to the path 'dinput8.dll' is denied.")]
    [InlineData(@"at App.Run() in C:\repo de Lucia\src\App.cs:line 12", "at App.Run() in App.cs:line 12")]
    [InlineData(@"Está en C:\Users\lucia\", "Está en (carpeta)")]
    [InlineData(@"Está en \\servidor\fotos\captura.png", "Está en captura.png")]
    [InlineData("Está en C:/Users/lucia/Desktop/captura.png", "Está en captura.png")]
    [InlineData(@"Está en C:\Juegos\Fotos d'Ana Gomez\captura.png", "Está en captura.png")]
    [InlineData(@"Could not find file 'C:\Users\lucia\Documents\Carta a Marta Gomez'.", "Could not find file '(carpeta)'.")]
    [InlineData(@"Access to 'D:\Juegos de Pau d'Orca\mods\dinput8.dll' is denied, or to 'E:\otro sitio'.", "Access to 'dinput8.dll' is denied, or to '(carpeta)'.")]
    [InlineData(@"Se cierra al abrir D:\Mis juegos\mods\a.dll y sale 'mal' a 30/60", "Se cierra al abrir a.dll y sale 'mal' a 30/60")]
    // who they are
    [InlineData("Soy Lucía y el equipo se llama ally-de-lucia", "Soy (usuario) y el equipo se llama (equipo)")]
    [InlineData("Escríbeme a lucia.perez+juegos@example.com, gracias", "Escríbeme a (correo), gracias")]
    [InlineData("Mi cuenta es 76561198000000000", "Mi cuenta es (cuenta de Steam)")]
    [InlineData("ghp_abcdefghijklmnopqrstuvwxyz0123456789 no va", "(clave) no va")]
    // and nothing else
    [InlineData("El panel tarda 1:30 en salir, a 40 FPS / 60 Hz y sale «C: no válido»", "El panel tarda 1:30 en salir, a 40 FPS / 60 Hz y sale «C: no válido»")]
    [InlineData("Las luciérnagas se ven mal", "Las luciérnagas se ven mal")]
    [InlineData("Mira https://github.com/sivvis-coding/omnikami/issues", "Mira https://github.com/sivvis-coding/omnikami/issues")]
    public void Takes_out_what_says_who_the_player_is(string text, string clean) => Assert.Equal(clean, _cleaner.Clean(text));

    [Fact]
    public void A_very_short_name_is_left_alone_or_no_word_would_be_safe() =>
        Assert.Equal("Yo no sé", new Cleaner("no", "yo", @"C:\Users\no").Clean("Yo no sé"));

    [Fact]
    public void Cleaning_twice_changes_nothing()
    {
        var once = _cleaner.Clean(@"Lucía, en C:\Users\lucia\x.log, lucia@example.com");
        Assert.Equal(once, _cleaner.Clean(once));
    }

    [Theory]
    [InlineData("usuario", "equipo")]
    [InlineData("Usuário", "EQUIPO")]
    public void An_account_called_like_what_takes_its_place_says_nothing(string user, string machine) =>
        Assert.Equal("El usuario no ve el equipo", new Cleaner(user, machine, @"C:\Users\usuario").Clean("El usuario no ve el equipo"));
}
