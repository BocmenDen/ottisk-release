namespace NovguGuide.Guide.Contracts;

public static class PreferenceDerivation
{
    public static Preferences Derive(Preferences p)
    {

        if (p.TimeBudgetMinutes is { } budget && !p.Explicit.Contains(nameof(Preferences.TextLength)))
            p.TextLengthDerived(budget <= 60 ? TextLength.Short : TextLength.Medium);

        if (!p.Explicit.Contains(nameof(Preferences.NarrativeStyle)))
        {
            if (p.WithKids) p.NarrativeStyleDerived(NarrativeStyle.Kids);
            else if (p.Presentation is { } pres) p.NarrativeStyleDerived(pres == Presentation.Brief ? NarrativeStyle.Facts : NarrativeStyle.Story);
        }
        if (p.WithKids && !p.Explicit.Contains(nameof(Preferences.Complexity))) p.ComplexityDerived(Complexity.Simple);

        if (p.Interests.Count > 0)
        {
            if (!p.Explicit.Contains(nameof(Preferences.TopicWeights)))
            {
                var w = new TopicWeights { History = 2, Legends = 2, Architecture = 2, Culture = 2, Archaeology = 2, People = 2, Curiosities = 3 };
                foreach (var i in p.Interests)
                    switch (i)
                    {
                        case Interest.Architecture: w.Architecture = 5; break;
                        case Interest.HistoryPeople: w.History = 5; w.People = 5; w.Archaeology = 3; break;
                        case Interest.Legends: w.Legends = 5; w.Curiosities = 4; break;
                        case Interest.Art: w.Culture = 5; break;
                        case Interest.Curiosities: w.Curiosities = 5; break;
                        case Interest.Traditions: w.Culture = 5; w.People = Math.Max(w.People, 4); break;
                        case Interest.Museums: w.Culture = 5; w.History = Math.Max(w.History, 4); break;
                    }
                p.TopicWeightsDerived(w);
            }
            if (p.Interests.Contains(Interest.Legends) && !p.Explicit.Contains(nameof(Preferences.LegendDensity)))
                p.LegendDensityDerived(LegendDensity.High);
            p.PreferredCategories = p.Interests.SelectMany(PlaceInterest.Categories).Distinct().ToList();
        }
        return p;
    }
}
