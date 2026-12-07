namespace Dottor.BlazorAI.Web.Agents;

public sealed class ToyCatalog
{
    private static readonly Toy[] Toys =
    [
        new("telescopio-junior", "Telescopio junior", "astronomia", "telescopio telescope stelle", false),
        new("binocolo-astronomico", "Binocolo astronomico junior", "astronomia", "binocolo binoculars stelle", true),
        new("planetario", "Planetario delle costellazioni", "astronomia", "planetario proiettore stelle", true),
        new("trenino", "Trenino in legno", "costruzioni", "trenino treno train", true),
        new("robot", "Robot programmabile", "robotica", "robot coding", false),
        new("kit-circuiti", "Kit di circuiti luminosi", "robotica", "robotica elettronica coding", true)
    ];

    public ToySearchResult[] Search(string query)
    {
        var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return Toys
            .Where(toy => terms.Length > 0 && terms.All(term =>
                $"{toy.Id} {toy.Name} {toy.Category} {toy.Keywords}".Contains(term, StringComparison.OrdinalIgnoreCase)))
            .Select(toy => new ToySearchResult(toy.Id, toy.Name, toy.Category))
            .ToArray();
    }

    public ToyAvailability? CheckAvailability(string toyId)
    {
        var toy = Toys.FirstOrDefault(toy => toy.Id.Equals(toyId.Trim(), StringComparison.OrdinalIgnoreCase));
        return toy is null ? null : new(toy.Name, toy.InStock);
    }

    private sealed record Toy(string Id, string Name, string Category, string Keywords, bool InStock);
}

public sealed record ToySearchResult(string Id, string Name, string Category);

public sealed record ToyAvailability(string Name, bool InStock);
