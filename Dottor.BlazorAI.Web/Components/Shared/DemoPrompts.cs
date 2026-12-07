namespace Dottor.BlazorAI.Web.Components.Shared;

/// <summary>Prompt shared by Demo 1 and Demo 2 so the only visible difference is streaming.</summary>
public static class DemoPrompts
{
    public const string DeliveryPlan =
        "Prepara il piano delle consegne della notte di Natale per una slitta con 9 renne: " +
        "4 tappe (Rovaniemi, Roma, Città del Capo, Tokyo). Per ogni tappa indica orario di arrivo, " +
        "regali da consegnare e un rischio meteo. Rispondi in italiano con una tabella e una riga finale di sintesi.";
}
