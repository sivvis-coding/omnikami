using SoraKami.Games;

namespace SoraKami.Performance.Tests;

public class OrdersTests
{
    // What the model that turns speech into text wrote for three voices saying each of them.
    [Theory]
    [InlineData("Ponlo a 40.", 40)] [InlineData("Polo A40.", 40)] [InlineData("Poloa 60.", 60)] [InlineData("Polo a 60.", 60)]
    [InlineData("40 FPS.", 40)] [InlineData("Treinta.", 30)]
    // And what others would say.
    [InlineData("Oye, ponlo a cuarenta y cinco, por favor.", 45)] [InlineData("Límite de ciento veinte", 120)] [InlineData("Venga, pónmelo a 60 FPS", 60)]
    [InlineData("Súbelo a 60.", 60)] [InlineData("Baja el límite a 30 FPS.", 30)] [InlineData("Ponlo 40.", 40)]
    [InlineData("Anda, ponlo a 40.", 40)] [InlineData("Venga, a cuarenta.", 40)] [InlineData("Ponla 40.", 40)] [InlineData("Ponlos a 40.", 40)]
    public void A_limit_is_a_number(string heard, int fps) => Assert.Equal(new Order.Cap(fps), Orders.Understand(heard));

    [Theory]
    [InlineData("Sin límite.")] [InlineData("Quítale el límite.")] [InlineData("Sinlímite.")] [InlineData("Sin límites.")] [InlineData("Quita límite.")] [InlineData("Déjalo sin límite.")] [InlineData("Quita el límite de FPS.")] [InlineData("Quitar el límite de FPS.")]
    public void A_limit_can_be_taken_off(string heard) => Assert.Equal(new Order.Cap(null), Orders.Understand(heard));

    [Theory]
    [InlineData("Déjalo como estaba.")] [InlineData("Deshazlo todo.")] [InlineData("Dehaz")] [InlineData("Vuelve atrás.")] [InlineData("Déjalo como estava.")]
    public void Everything_can_go_back(string heard) => Assert.Equal(new Order.Undo(), Orders.Understand(heard));

    [Theory]
    [InlineData("Va tirones.", Symptom.Stutter)] [InlineData("Me va al tirones.", Symptom.Stutter)] [InlineData("Me va mal.", Symptom.Stutter)] [InlineData("Quiero más fluidez.", Symptom.Stutter)]
    [InlineData("Me va mal, quiero más fluidez.", Symptom.Stutter)] [InlineData("No va fluido.", Symptom.Stutter)] [InlineData("Oye, el juego va mal.", Symptom.Stutter)] [InlineData("Quiero más FPS.", Symptom.Stutter)] [InlineData("Está borroso.", Symptom.Blurry)] [InlineData("Se ve borroso.", Symptom.Blurry)] [InlineData("Se ve mal.", Symptom.Blurry)]
    public void It_may_be_what_bothers_the_player(string heard, Symptom symptom) => Assert.Equal(new Order.Help(symptom), Orders.Understand(heard));

    [Theory]
    // Questions, and more than one thing: somebody else has to think about them.
    [InlineData("¿Por qué va a tirones?")] [InlineData("Por qué va a tirones.")] [InlineData("¿Me conviene limitarlo a cuarenta?")] [InlineData("Me conviene limitarlo a 40.")]
    [InlineData("¿A cuántos FPS va?")] [InlineData("¡Qué trofeo me falta!")] [InlineData("¿Ponlo a 40?")]
    [InlineData("Quiero verlo mejor aunque pierda FPS.")] [InlineData("Ponlo a 40 y quita la niebla.")] [InlineData("Se ve borroso y va a tirones.")]
    [InlineData("Se ve mal, ponlo a 40.")] [InlineData("Va a tirones cuando abro el mapa.")] [InlineData("Baja las sombras.")]
    // The opposite.
    [InlineData("No va mal.")] [InlineData("Ya no va a tirones.")] [InlineData("No lo pongas a 40.")] [InlineData("No quites el límite.")] [InlineData("No se ve borroso.")]
    [InlineData("No va a tirones.")] [InlineData("El juego no va a tirones.")] [InlineData("El juego no va mal.")] [InlineData("El juego no se ve borroso.")] [InlineData("Ni va a tirones.")]
    [InlineData("Quiero que vaya menos fluido.")] [InlineData("Quiero que vaya peor.")] [InlineData("Va fluido.")] [InlineData("No deshaz los cambios.")] [InlineData("Un límite de FPS.")]
    [InlineData("No quiero más FPS.")] [InlineData("No quiero que se vea mejor.")] [InlineData("No me va a tirones.")]
    [InlineData("No quite el límite de FPS.")] [InlineData("Ponlo con límite.")] [InlineData("Con límite de FPS.")] [InlineData("Déjalo como está.")] [InlineData("Ponlo como está.")]
    [InlineData("Con 40 FPS.")] [InlineData("Con el límite a 40.")] // that is how something else begins
    // How much, or of what, and not up to where.
    [InlineData("Pon el límite a 20 más.")] [InlineData("Súbelo 20.")] [InlineData("Bájalo 20 FPS.")] [InlineData("Ponlo en 25 W.")] [InlineData("Ponlo a 40 %.")] [InlineData("Ponlo a 40 y algo.")]
    [InlineData("Ponlo al 80.")] [InlineData("Déjalo al treinta.")] [InlineData("Súbelo al 60.")]
    [InlineData("Ponla a ochenta.")] [InlineData("Ponla en 80.")] [InlineData("Déjala en cuarenta.")] [InlineData("Déjala a 40.")] [InlineData("Pónmela a 50.")]
    [InlineData("Fíjala en 60.")] [InlineData("Limítala a 60.")] // the sharpness, the screen, the battery…
    [InlineData("Anda a 40 FPS.")] [InlineData("Anda a cuarenta.")] // that is how it runs
    [InlineData("Quita el límite de TDP.")] [InlineData("Quita el límite de la CPU.")] [InlineData("Quita el tope de GPU.")] [InlineData("Quiero más FOV.")]
    // To be heard, and not seen.
    [InlineData("El juego se oye mal.")] [InlineData("Se oye mal.")] [InlineData("Quiero oírlo mejor.")] [InlineData("Quiero que se oiga mejor.")] [InlineData("Quiero que suene mejor.")]
    // Cut short.
    [InlineData("Ponlo a.")] [InlineData("Ponlo a...")] [InlineData("Límite.")] [InlineData("Quiero.")] [InlineData("Pon el límite a.")]
    // Nothing to do with it, or not clear enough.
    [InlineData("Apunta un fallo.")] [InlineData("El panel no se cierra.")] [InlineData("Aplícalo.")] [InlineData("Sí.")] [InlineData("No")] [InlineData("Otra vez.")]
    [InlineData("Desad.")] [InlineData("De suf.")] [InlineData("Ponlo a 10.")] [InlineData("Ponlo a 500.")] [InlineData("Entre 40 y 60.")] [InlineData("")] [InlineData("...")]
    public void The_rest_is_for_somebody_else(string heard) => Assert.Null(Orders.Understand(heard));
}
