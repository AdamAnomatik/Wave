using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;

namespace Wave;

internal static class L
{
    internal static LanguageState State { get; } = new();
    public static bool IsEnglish => State.English;
    public static string T(string ru, string en) => IsEnglish ? en : ru;
    public static string Normalize(string? choice) => choice is "ru" or "en" ? choice : "system";
    public static void Use(string choice)
    {
        string code = Normalize(choice);
        if (code == "system") code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        State.Update(code != "ru");
    }
}

internal sealed class LanguageState : INotifyPropertyChanged
{
    public bool English { get; private set; }
    public event PropertyChangedEventHandler? PropertyChanged;
    public void Update(bool english)
    {
        if (English == english) return;
        English = english;
        PropertyChanged?.Invoke(this, new(nameof(English)));
    }
}

// Each binding stays attached when the user changes language with the window open.
[MarkupExtensionReturnType(typeof(string))]
public sealed class TrExtension(string ru, string en) : MarkupExtension, IValueConverter
{
    public override object ProvideValue(IServiceProvider services) =>
        new Binding(nameof(LanguageState.English)) { Source = L.State, Converter = this, Mode = BindingMode.OneWay }.ProvideValue(services);
    public object Convert(object value, Type type, object parameter, CultureInfo culture) => value is true ? en : ru;
    public object ConvertBack(object value, Type type, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
