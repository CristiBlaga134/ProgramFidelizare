using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Fidelizare.Core.Model;

namespace Fidelizare.App.Infrastructure;

/// <summary>
/// Construiește într-un panou câmpurile definite de magazin și le citește înapoi.
///
/// Controalele nu pot fi scrise în XAML, pentru că nu se știe dinainte nici câte
/// sunt, nici ce tip au: fiecare magazin își definește propriile câmpuri. Le
/// folosesc fișa clientului, cu toate câmpurile, și înscrierea de la casă, doar cu
/// cele obligatorii.
/// </summary>
public sealed class CustomFieldsEditor(Panel host)
{
    /// <summary>Controlul de editare al fiecărui câmp, pe identificatorul definiției.</summary>
    private readonly Dictionary<int, FrameworkElement> _controls = [];

    private IReadOnlyList<CustomFieldDefinition> _fields = [];

    public void Build(IReadOnlyList<CustomFieldDefinition> fields, IReadOnlyDictionary<int, string?>? values = null)
    {
        _fields = fields;
        host.Children.Clear();
        _controls.Clear();

        foreach (var field in _fields)
        {
            host.Children.Add(new TextBlock
            {
                Text = (field.Label + (field.IsRequired ? " *" : string.Empty)).ToUpperInvariant(),
                Style = (Style)host.FindResource("FieldLabel"),
                Margin = new Thickness(0, 14, 0, 4),
            });

            string? current = null;
            values?.TryGetValue(field.Id, out current);

            var control = CreateControl(field, current);
            _controls[field.Id] = control;
            host.Children.Add(control);
        }
    }

    /// <summary>Citește valorile completate, în forma în care se salvează în baza de date.</summary>
    public Dictionary<int, string?> Read()
    {
        var values = new Dictionary<int, string?>();

        foreach (var field in _fields)
        {
            if (!_controls.TryGetValue(field.Id, out var control))
                continue;

            values[field.Id] = control switch
            {
                CheckBox check => check.IsChecked == true ? "da" : null,
                DatePicker picker => picker.SelectedDate?.ToString("dd.MM.yyyy"),
                ComboBox combo => combo.SelectedItem as string,
                TextBox text => string.IsNullOrWhiteSpace(text.Text) ? null : text.Text.Trim(),
                _ => null,
            };
        }

        return values;
    }

    private static FrameworkElement CreateControl(CustomFieldDefinition field, string? value) => field.Kind switch
    {
        CustomFieldKind.YesNo => new CheckBox
        {
            Content = field.Label,
            IsChecked = string.Equals(value, "da", StringComparison.OrdinalIgnoreCase),
            Margin = new Thickness(0, 2, 0, 0),
        },

        CustomFieldKind.Date => new DatePicker
        {
            SelectedDate = CsvDate(value),
        },

        CustomFieldKind.Choice => BuildChoice(field, value),

        _ => new TextBox { Text = value ?? string.Empty },
    };

    private static ComboBox BuildChoice(CustomFieldDefinition field, string? value)
    {
        var box = new ComboBox { IsEditable = false };

        // Prima intrare goală există ca să se poată reveni la „necompletat” pe un
        // câmp care nu este obligatoriu.
        if (!field.IsRequired)
            box.Items.Add(string.Empty);

        foreach (var option in field.ChoiceList)
            box.Items.Add(option);

        box.SelectedItem = field.ChoiceList.FirstOrDefault(
            o => string.Equals(o, value, StringComparison.OrdinalIgnoreCase));

        return box;
    }

    private static DateTime? CsvDate(string? value) =>
        DateTime.TryParse(value, CultureInfo.CurrentCulture, DateTimeStyles.None, out var parsed) ? parsed : null;
}
