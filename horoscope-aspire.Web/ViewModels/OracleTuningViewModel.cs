using horoscope_aspire.Web.Models;

namespace horoscope_aspire.Web.ViewModels;

public sealed class OracleTuningViewModel : ViewModelBase
{
    public const double MinTemperature = 0.4;
    public const double MaxTemperature = 1.3;
    public const double DefaultTemperature = 0.8;
    public const int MinMaxTokens = 120;
    public const int MaxMaxTokens = 480;
    public const int DefaultMaxTokens = 320;

    private HoroscopeCategory _selectedCategory = HoroscopeCatalog.Categories[0];
    private bool _isDailyMode = true;
    private bool _isTuningExpanded;
    private double _temperature = DefaultTemperature;
    private int _maxNewTokens = DefaultMaxTokens;

    public HoroscopeCategory SelectedCategory => _selectedCategory;

    public bool IsDailyMode => _isDailyMode;

    public bool IsTuningExpanded => _isTuningExpanded;

    public double Temperature => _temperature;

    public int MaxNewTokens => _maxNewTokens;

    public void SelectCategory(HoroscopeCategory category)
    {
        ArgumentNullException.ThrowIfNull(category);
        SetProperty(ref _selectedCategory, category, nameof(SelectedCategory));
    }

    public void SetReadingMode(bool isDailyMode)
    {
        SetProperty(ref _isDailyMode, isDailyMode, nameof(IsDailyMode));
    }

    public void ToggleTuningPanel()
    {
        SetProperty(ref _isTuningExpanded, !_isTuningExpanded, nameof(IsTuningExpanded));
    }

    public void SetTemperature(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            return;
        }

        var clamped = Math.Round(Math.Clamp(value, MinTemperature, MaxTemperature), 2);
        SetProperty(ref _temperature, clamped, nameof(Temperature));
    }

    public void SetMaxNewTokens(int value)
    {
        var clamped = Math.Clamp(value, MinMaxTokens, MaxMaxTokens);
        SetProperty(ref _maxNewTokens, clamped, nameof(MaxNewTokens));
    }

    public void ResetDefaults()
    {
        SetProperty(ref _temperature, DefaultTemperature, nameof(Temperature));
        SetProperty(ref _maxNewTokens, DefaultMaxTokens, nameof(MaxNewTokens));
    }
}
