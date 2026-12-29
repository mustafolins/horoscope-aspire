using System.Globalization;
using horoscope_aspire.Web.Models;

namespace horoscope_aspire.Web.ViewModels;

public sealed class ZodiacSelectionViewModel : ViewModelBase
{
    public static (int Number, string Name)[] Months { get; } =
    [
        (1, "January"),
        (2, "February"),
        (3, "March"),
        (4, "April"),
        (5, "May"),
        (6, "June"),
        (7, "July"),
        (8, "August"),
        (9, "September"),
        (10, "October"),
        (11, "November"),
        (12, "December"),
    ];

    private ZodiacSign _selectedSign;
    private int _birthMonth;
    private int _birthDay;
    private string? _birthdayMatchMessage;

    public ZodiacSelectionViewModel(DateOnly? initialDate = null)
    {
        var date = initialDate ?? DateOnly.FromDateTime(DateTime.Today);
        _birthMonth = date.Month;
        _birthDay = date.Day;
        _selectedSign = ZodiacCatalog.FromBirthDate(date);
    }

    public ZodiacSign SelectedSign => _selectedSign;

    public int BirthMonth => _birthMonth;

    public int BirthDay => _birthDay;

    public int MaxDaysInBirthMonth => DateTime.DaysInMonth(2024, _birthMonth);

    public string? BirthdayMatchMessage => _birthdayMatchMessage;

    public void SelectSign(ZodiacSign sign)
    {
        ArgumentNullException.ThrowIfNull(sign);

        SetProperty(ref _selectedSign, sign, nameof(SelectedSign));
        SetProperty(ref _birthdayMatchMessage, null, nameof(BirthdayMatchMessage));
    }

    public void SetBirthMonth(int month)
    {
        var clampedMonth = Math.Clamp(month, 1, 12);
        var previousMaxDays = MaxDaysInBirthMonth;

        SetProperty(ref _birthMonth, clampedMonth, nameof(BirthMonth));

        var currentMaxDays = MaxDaysInBirthMonth;
        if (previousMaxDays != currentMaxDays)
        {
            OnPropertyChanged(nameof(MaxDaysInBirthMonth));
        }

        var clampedDay = Math.Clamp(_birthDay, 1, currentMaxDays);
        SetProperty(ref _birthDay, clampedDay, nameof(BirthDay));

        ApplyBirthdayLookup();
    }

    public void SetBirthDay(int day)
    {
        var clampedDay = Math.Clamp(day, 1, MaxDaysInBirthMonth);
        SetProperty(ref _birthDay, clampedDay, nameof(BirthDay));

        ApplyBirthdayLookup();
    }

    public void ApplyBirthdayLookup()
    {
        var matched = ZodiacCatalog.FromBirthDate(_birthMonth, _birthDay);
        SetProperty(ref _selectedSign, matched, nameof(SelectedSign));

        var monthLabel = CultureInfo.InvariantCulture.DateTimeFormat.GetAbbreviatedMonthName(_birthMonth);
        SetProperty(
            ref _birthdayMatchMessage,
            $"{monthLabel} {_birthDay} aligns with {matched.Name} ({matched.Symbol})",
            nameof(BirthdayMatchMessage));
    }
}
