using System.Collections.ObjectModel;
using horoscope_aspire.Web.Models;

namespace horoscope_aspire.Web.ViewModels;

public sealed class ReadingJournalViewModel : ViewModelBase
{
    public const int MaxEntries = 25;

    private readonly List<HoroscopeReadingEntry> _entries = [];
    private readonly ReadOnlyCollection<HoroscopeReadingEntry> _readOnlyEntries;
    private HoroscopeReadingEntry? _currentReading;

    public ReadingJournalViewModel()
    {
        _readOnlyEntries = _entries.AsReadOnly();
    }

    public IReadOnlyList<HoroscopeReadingEntry> Entries => _readOnlyEntries;

    public HoroscopeReadingEntry? CurrentReading => _currentReading;

    public int Count => _entries.Count;

    public void RecordReading(HoroscopeReadingEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var previousCount = _entries.Count;
        _entries.Insert(0, entry);
        if (_entries.Count > MaxEntries)
        {
            _entries.RemoveAt(_entries.Count - 1);
        }

        SetProperty(ref _currentReading, entry, nameof(CurrentReading));
        OnPropertyChanged(nameof(Entries));

        if (previousCount != _entries.Count)
        {
            OnPropertyChanged(nameof(Count));
        }
    }

    public void SelectEntry(HoroscopeReadingEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        SetProperty(ref _currentReading, entry, nameof(CurrentReading));
    }

    public void Clear()
    {
        if (_entries.Count == 0)
        {
            return;
        }

        _entries.Clear();
        OnPropertyChanged(nameof(Entries));
        OnPropertyChanged(nameof(Count));
    }

    public bool IsActive(HoroscopeReadingEntry entry) => ReferenceEquals(entry, _currentReading);

    public static string BuildSnippet(string text, int maxLength = 128)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var normalized = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return normalized.Length <= maxLength
            ? normalized
            : $"{normalized[..(maxLength - 1)].TrimEnd()}…";
    }
}
