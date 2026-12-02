using VideoTrimmer.Models;

namespace VideoTrimmer.Localization;

public sealed class LocalizationService(Preferences preferences)
{
    public string Text(string arabic, string english) => preferences.Arabic ? arabic : english;
    public string Name => Text(Product.ArabicName, Product.Name);
}
