using System.Globalization;
using System.Windows.Data;
using System.Windows.Automation;

namespace EquityFlow;

// Data remains canonical for sorting, record identity, calculations, filtering and CSV.
public sealed class SinhalaCell : IValueConverter
{
    public static readonly SinhalaCell Instance = new();
    public static bool HasLabels(Type type, string field) =>
        type.IsEnum || type == typeof(bool) || type == typeof(string) &&
            field is "Kind" or "Side" or "State" or "Type" or "Status" or "Measure" or "Condition" or "Coverage" or "Destination" or "Action";

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if(value is null || value == DependencyProperty.UnsetValue)return value!;
        return Display(value,parameter as string ?? "");
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;

    public static object Display(object value, string field)
    {
        if(value is bool b)return b?"ඔව්":"නැත";
        if(value is Enum type)return Lexicon.Translate(type.ToString());
        if(value is string column && field=="Mapping")return column switch
        {
            "Ignore"=>"නොසලකන්න","Other"=>"වෙනත් ගාස්තු","State"=>"තත්ත්වය",
            "Ordered"=>"ඇණවුම් කළ දිනය","Filled"=>"ගනුදෙනු දිනය","Settlement"=>"පියවීමේ දිනය",
            _=>UI.Heading(column)
        };
        if(value is not string s || !HasLabels(typeof(string),field))return value;
        if(field=="Status" && s.StartsWith("Partial  ",StringComparison.Ordinal))
            return "අර්ධ වශයෙන්  "+s["Partial  ".Length..];
        return Lexicon.Translate(s);
    }

    public static void Bind(ComboBox control,string field="Type")
    {
        // Only the item template is localized. The header and callback read the original SelectedItem.
        var label = new FrameworkElementFactory(typeof(TextBlock));
        label.SetBinding(TextBlock.TextProperty,new Binding {Converter=Instance, ConverterParameter=field, Mode=BindingMode.OneWay});
        label.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);
        label.SetBinding(FrameworkElement.ToolTipProperty,new Binding {RelativeSource=RelativeSource.Self,Path=new PropertyPath(TextBlock.TextProperty)});
        control.ItemTemplate = new DataTemplate { VisualTree=label };
        void Name() => AutomationProperties.SetHelpText(control,Display(control.SelectedItem ?? "",field).ToString());
        control.SelectionChanged+=(_,_)=>Name();
        Name();
    }
}
