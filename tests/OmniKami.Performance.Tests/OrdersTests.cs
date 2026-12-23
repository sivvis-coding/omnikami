using OmniKami.Games;

namespace OmniKami.Performance.Tests;

public class OrdersTests
{
    // What the model that turns speech into text wrote for three voices saying each of them.
    [Theory]
    [InlineData("Ponlo a 40.", 40)] [InlineData("Polo A40.", 40)] [InlineData("Poloa 60.", 60)] [InlineData("Polo a 60.", 60)]
    [InlineData("40 FPS.", 40)] [InlineData("Treinta.", 30)]
    // And what others would say.
    [InlineData("Oye, ponlo a cuarenta y cinco, por favor.", 45)] [InlineData("Límite de ciento veinte", 120)] [InlineData("Venga, pónmelo a 60 FPS", 60)]
    public void A_limit_is_a_number(string heard, int fps) => Assert.Equal(new Order.Cap(fps), Orders.Understand(heard));

    [Theory]
    [InlineData("Sin límite.")] [InlineData("Quítale el límite.")]
    public void There_may_be_none(string heard) => Assert.Equal(new Order.Cap(null), Orders.Understand(heard));

    [Theory]
    [InlineData("Déjalo como estaba.")] [InlineData("Deshazlo todo.")] [InlineData("Dehaz")] [InlineData("Vuelve atrás.")]
    public void Everything_can_go_back(string heard) => Assert.Equal(new Order.Undo(), Orders.Understand(heard));

    [Theory]
    [InlineData("Va tirones.", Symptom.Stutter)] [InlineData("Me va mal.", Symptom.Stutter)] [InlineData("Quiero más fluidez.", Symptom.Stutter)]
    [InlineData("Me va mal, quiero más fluidez.", Symptom.Stutter)] [InlineData("Se ve borroso.", Symptom.Blurry)] [InlineData("Se ve mal.", Symptom.Blurry)]
    public void It_may_be_what_bothers_the_player(string heard, Symptom symptom) => Assert.Equal(new Order.Help(symptom), Orders.Understand(heard));

    [Theory]
    // Questions, and more than one thing: somebody else has to think about them.
    [InlineData("¿Por qué va a tirones?")] [InlineData("Por qué va a tirones.")] [InlineData("¿Me conviene limitarlo a cuarenta?")] [InlineData("Me conviene limitarlo a 40.")]
    [InlineData("¿A cuántos FPS va?")] [InlineData("¡Qué trofeo me falta!")] [InlineData("¿Ponlo a 40?")]
    [InlineData("Quiero verlo mejor aunque pierda FPS.")] [InlineData("Ponlo a 40 y quita la niebla.")] [InlineData("Se ve borroso y va a tirones.")]
    [InlineData("Se ve mal, ponlo a 40.")] [InlineData("Va a tirones cuando abro el mapa.")] [InlineData("Baja las sombras.")]
    // The opposite.
    [InlineData("No va mal.")] [InlineData("Ya no va a tirones.")] [InlineData("No lo pongas a 40.")] [InlineData("No quites el límite.")] [InlineData("No se ve borroso.")]
    // Nothing to do with it, or not clear enough.
    [InlineData("Apunta un fallo.")] [InlineData("El panel no se cierra.")] [InlineData("Aplícalo.")] [InlineData("Sí.")] [InlineData("No")] [InlineData("Otra vez.")]
    [InlineData("Desad.")] [InlineData("De suf.")] [InlineData("Ponlo a 10.")] [InlineData("Ponlo a 500.")] [InlineData("Entre 40 y 60.")] [InlineData("")] [InlineData("...")]
    public void The_rest_is_for_somebody_else(string heard) => Assert.Null(Orders.Understand(heard));
}
