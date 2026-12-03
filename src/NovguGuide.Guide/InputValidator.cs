using NovguGuide.Guide.Contracts;

namespace NovguGuide.Guide;

public static class InputValidator
{
    public static Preferences Prefs(Preferences? p)
    {
        var prefs = p ?? new Preferences();
        var errors = PreferenceRules.Validate(prefs);
        if (errors.Count > 0) throw new GuideValidationException("Некорректный профиль предпочтений.", errors);
        return PreferenceDerivation.Derive(prefs);
    }

    public static void Location(GeoPoint? p, string field, bool required)
    {
        if (p is null)
        {
            if (required) throw new GuideValidationException("Нужны координаты.", new Dictionary<string, string[]> { [field] = ["Обязательное поле."] });
            return;
        }
        if (!Geo.IsValid(p))
            throw new GuideValidationException("Координаты вне допустимого диапазона.",
                new Dictionary<string, string[]> { [field] = ["latitude −90..90, longitude −180..180."] });
    }

    public static History History(History? h)
    {
        var history = h ?? new History();
        history.ViewedObjects ??= [];
        history.PreviousRoutes ??= [];
        var errors = new Dictionary<string, string[]>();
        if (history.ViewedObjects.Count > InputLimits.MaxViewedObjects)
            errors["history.viewedObjects"] = [$"Не больше {InputLimits.MaxViewedObjects} записей."];
        if (history.PreviousRoutes.Count > InputLimits.MaxPreviousRoutes)
            errors["history.previousRoutes"] = [$"Не больше {InputLimits.MaxPreviousRoutes} маршрутов."];
        if (history.PreviousRoutes.Any(r => (r.PointIds?.Count ?? 0) > InputLimits.MaxPointsPerRoute))
            errors["history.previousRoutes.pointIds"] = [$"Не больше {InputLimits.MaxPointsPerRoute} точек в маршруте."];
        if (history.ViewedObjects.Any(v => string.IsNullOrWhiteSpace(v.ObjectId)))
            errors["history.viewedObjects.objectId"] = ["objectId обязателен."];
        if (errors.Count > 0) throw new GuideValidationException("История превышает документированные лимиты.", errors, status: 422, code: "history_limit_exceeded");
        return history;
    }
}
