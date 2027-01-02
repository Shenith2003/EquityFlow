global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Media;
global using System.Windows.Input;
global using System.IO;
global using static EquityFlow.UI;
global using static EquityFlow.Workspace;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Automation;
using System.Globalization;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace EquityFlow;
public static class UI
{
    public static SolidColorBrush B(string key) => key.StartsWith('#')?new((Color)ColorConverter.ConvertFromString(key)):(SolidColorBrush)Application.Current.Resources[key];
    public static bool Dark, Sinhala;
    public static string Label(string text)=>Sinhala?Lexicon.Translate(text):text;
    public static string Heading(string field)=>Sinhala?field switch
    {
        "Open"=>"ආරම්භක මිල","Close"=>"අවසාන මිල",_=>Label(Title(field))
    }:Title(field);
    public static string Message(string text)=>Sinhala?Lexicon.Message(text):text;
    public static void Theme(string mode)
    {
        Dark=mode=="Dark"||mode=="System"&&Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1) is 0;
        var r=Application.Current.Resources;
        if(r.MergedDictionaries.Count==0)r.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("Theme.xaml",UriKind.Relative)});
        foreach(var (key,light,dark) in new[]{
            ("Canvas","#F5F8FC","#0F172A"),("Card","#FFFFFF","#1E293B"),("Ink","#0F172A","#F8FAFC"),("Soft","#53647E","#B0C0D5"),
            ("Edge","#E2E8F0","#35465D"),("Accent","#2159D8","#80BBFF"),("Tint","#EBF3FF","#263E60"),
            ("Good","#08794E","#4ADE80"),("Bad","#C12D3B","#FF8E92"),("Warning","#925407","#FBBF24")})
            r[key]=B(Dark?dark:light);
    }
    public static T Gap<T>(this T item,double left=0,double top=0,double right=0,double bottom=0) where T:FrameworkElement {item.Margin=new(left,top,right,bottom);return item;}
    public static TextBlock Txt(string text,double size=13,string brush="Ink",bool bold=false)=>new(){Text=Label(text),FontSize=size,Foreground=B(brush),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
    public static TextBlock Glyph(string icon,string color="Soft",double size=16)=>new(){Text=icon,FontFamily=new("Segoe MDL2 Assets"),FontSize=size,Foreground=B(color),VerticalAlignment=VerticalAlignment.Center};
    public static StackPanel Col(params UIElement[] children){var p=new StackPanel();foreach(var c in children)p.Children.Add(c);return p;}
    public static StackPanel Row(params UIElement[] children){var p=Col(children);p.Orientation=Orientation.Horizontal;return p;}
    public static WrapPanel Bar(params UIElement[] children){var p=new WrapPanel();foreach(var c in children)p.Children.Add(c);return p;}
    public static DockPanel Pair(UIElement left,UIElement right){var d=new DockPanel();DockPanel.SetDock(right,Dock.Right);d.Children.Add(right);d.Children.Add(left);return d;}
    public static Grid Split(UIElement left,UIElement right,double ratio=1)
    {
        var g=new Grid();g.ColumnDefinitions.Add(new(){Width=new(ratio,GridUnitType.Star)});g.ColumnDefinitions.Add(new(){Width=new(14)});g.ColumnDefinitions.Add(new());
        Grid.SetColumn(right,2);g.Children.Add(left);g.Children.Add(right);return g;
    }
    public static Border Card(UIElement child,double pad=18,string bg="Card") => new(){Background=B(bg),BorderBrush=B("Edge"),BorderThickness=new(1),CornerRadius=new(12),Padding=new(pad),Child=child};
    public static TextBlock H(string label)=>Txt(label,16,"Ink",true).Gap(bottom:12);
    public static Button Btn(string text,Action action,bool primary=false,string? tip=null)
    {
        var b=new Button{Content=Label(text),Command=new RelayCommand(()=>Guard(action)),ToolTip=tip==null?null:Label(tip),Margin=new(0,0,7,6)};
        if(primary){b.Background=B("#2563EB");b.Foreground=Brushes.White;b.BorderThickness=new(0);}
        AutomationProperties.SetName(b,Label(text));return b;
    }
    public static void Guard(Action a){try{a();}catch(Exception e){Error(e.Message);}}
    public static void Error(string text)=>MessageBox.Show(Message(text),"EquityFlow",MessageBoxButton.OK,MessageBoxImage.Warning);
    public static void Info(string text,string title="EquityFlow")=>MessageBox.Show(Message(text),Label(title),MessageBoxButton.OK,MessageBoxImage.Information);
    public static bool Yes(string text,string title="Confirm changes")=>MessageBox.Show(Message(text),Label(title),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    public static ComboBox Pick(IEnumerable<string> options,string? current=null,double width=double.NaN,Action<string>? change=null,bool localize=true)
    {
        var c=new ComboBox{Width=width,ItemsSource=options.ToArray(),SelectedValue=current};
        if(c.SelectedIndex<0)c.SelectedIndex=0;
        if(Sinhala && localize)SinhalaCell.Bind(c);
        if(change!=null)c.SelectionChanged+=(_,_)=>{if(c.SelectedItem is string s)Guard(()=>change(s));};
        return c;
    }
    public static ScrollViewer Scroll(UIElement child)=>new(){Content=child,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    public static string? OpenFile(string filter="All files|*.*"){var d=new OpenFileDialog{Filter=filter};return d.ShowDialog()==true?d.FileName:null;}
    public static string? OutFile(string name,string filter)
    {
        var d=new SaveFileDialog{Filter=filter,FileName=name,DefaultExt=Path.GetExtension(name)};
        if(d.ShowDialog()!=true)return null;
        if(!Path.GetExtension(name).Equals(Path.GetExtension(d.FileName),StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Save this export with the "+Path.GetExtension(name)+" extension.");
        return d.FileName;
    }
    public static string Title(string key)=>Regex.Replace(key.Replace("_"," "),"(?<=[a-z])(?=[A-Z])"," ");
    public static DataGrid Table<T>(IEnumerable<T> source,double height=340,Action<T>? select=null)
    {
        var g=new DataGrid{AutoGenerateColumns=false,IsReadOnly=true,CanUserAddRows=false,CanUserDeleteRows=false,RowHeight=39,Height=height,
          FontSize=13,EnableRowVirtualization=true,EnableColumnVirtualization=true,BorderThickness=new(0),GridLinesVisibility=DataGridGridLinesVisibility.Horizontal,
          HorizontalGridLinesBrush=B("Edge"),HeadersVisibility=DataGridHeadersVisibility.Column,Background=B("Card"),SelectionMode=DataGridSelectionMode.Single,ItemsSource=source.ToList()};
        foreach(var p in typeof(T).GetProperties().Where(p=>p.Name!="_"))
        {
            var t=Nullable.GetUnderlyingType(p.PropertyType)??p.PropertyType;
            var number=t==typeof(decimal)||t==typeof(int);
            var b=new Binding(p.Name){TargetNullValue="—",StringFormat=t==typeof(decimal)?"{0:#,##0.00########}":t==typeof(DateTime)?"{0:yyyy-MM-dd HH:mm}":null};
            if(Sinhala && SinhalaCell.HasLabels(t,p.Name))
            {
                b.Converter=SinhalaCell.Instance;
                b.ConverterParameter=p.Name;
                b.Mode=BindingMode.OneWay;
            }
            var style=new Style(typeof(TextBlock));
            if(number)style.Setters.Add(new Setter(TextBlock.TextAlignmentProperty,TextAlignment.Right));
            var col=new DataGridTextColumn{Header=Heading(p.Name),Binding=b,ElementStyle=style,MinWidth=76,MaxWidth=480,Width=DataGridLength.Auto,SortMemberPath=p.Name};
            g.Columns.Add(col);
        }
        if(select!=null)
        {
            void Run(){if(g.SelectedItem is T t)Guard(()=>select(t));}
            g.MouseDoubleClick+=(_,e)=>{if(ItemsControl.ContainerFromElement(g,e.OriginalSource as DependencyObject) is DataGridRow)Run();};
            g.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Run();}};
        }
        return g;
    }
}

public class Form : Window
{
    public readonly StackPanel ContentPanel=Col();
    public readonly WrapPanel Footer=Bar();
    public readonly Dictionary<string,Control> Fields=[];
    readonly TextBlock error=Txt("",13,"Bad");
    public Form(Window? owner,string title,double width=510,double height=680)
    {
        Title=Label(title)+"   •   EquityFlow";
        if(owner?.IsVisible==true)Owner=owner;
        WindowStartupLocation=Owner==null?WindowStartupLocation.CenterScreen:WindowStartupLocation.CenterOwner;
        Width=Math.Min(width,SystemParameters.WorkArea.Width-32);Height=Math.Min(height,SystemParameters.WorkArea.Height-24);
        Background=B("Card");Foreground=B("Ink");FontFamily=new("Segoe UI, Nirmala UI");FontSize=13;
        var dock=new DockPanel{Margin=new(24,19,18,12)};
        var head=H(title);DockPanel.SetDock(head,Dock.Top);dock.Children.Add(head);
        var bottom=Col(error.Gap(bottom:8),Footer);DockPanel.SetDock(bottom,Dock.Bottom);dock.Children.Add(bottom);
        dock.Children.Add(Scroll(ContentPanel.Gap(right:9)));Content=dock;
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape)Close();};
    }
    public void Add(UIElement c)=>ContentPanel.Children.Add(c);
    public void Note(string message)=>Add(Txt(message,13,"Soft").Gap(bottom:10));
    public T Field<T>(string label,T c) where T:Control
    {
        Fields[label]=c;
        string caption=label is "Open" or "Close"?Heading(label):Label(label);
        AutomationProperties.SetName(c,caption);
        Add(Txt(caption,12,"Soft",true).Gap(bottom:4));Add(c.Gap(bottom:11));return c;
    }
    public TextBox Text(string key,object? val=null,bool multi=false)
        =>Field(key,new TextBox{Text=val is DateTime d?d.ToString("yyyy-MM-dd HH:mm:ss"):val?.ToString()??"",AcceptsReturn=multi,TextWrapping=multi?TextWrapping.Wrap:TextWrapping.NoWrap,
            VerticalScrollBarVisibility=multi?ScrollBarVisibility.Auto:ScrollBarVisibility.Hidden,MinHeight=multi?82:35,MaxHeight=multi?168:35});
    public ComboBox Choice(string key,IEnumerable<string> options,string? val=null)
        =>Field(key,Pick(options,val,localize:key is not ("Portfolio" or "Broker account" or "To account")));
    public PasswordBox Secret(string key)=>Field(key,new PasswordBox{Padding=new(8),MinHeight=35,Background=B("Card"),Foreground=B("Ink"),CaretBrush=B("Accent")});
    public string S(string key,string fallback="")=>Fields.GetValueOrDefault(key) switch{TextBox t=>t.Text.Trim(),ComboBox c=>c.SelectedItem?.ToString()??fallback,PasswordBox p=>p.Password,_=>fallback};
    public string Required(string key)=>S(key).Length>0?S(key):throw new ArgumentException(Sinhala?$"‘{Label(key)}’ සඳහා අගයක් ඇතුළත් කරන්න.":$"Enter {key}.");
    public decimal N(string key,decimal? fallback=null)
    {
        if(S(key)==""&&fallback.HasValue)return fallback.Value;
        return decimal.TryParse(S(key),NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out var n)?n:throw new ArgumentException(Sinhala?$"‘{Heading(key)}’ සඳහා සංඛ්‍යාවක් ඇතුළත් කරන්න. දශම සඳහා තිතක් යොදන්න.":$"Enter a number for {key} using a decimal point.");
    }
    public decimal? Opt(string key)=>S(key)==""?null:N(key);
    public DateTime? When(string key)=>S(key)==""?null:Date(key);
    public DateTime Date(string key)=>DateTime.TryParseExact(S(key),["yyyy-MM-dd","yyyy-MM-dd HH:mm","yyyy-MM-dd HH:mm:ss"],CultureInfo.InvariantCulture,DateTimeStyles.None,out var d)?d:throw new ArgumentException(Sinhala?$"‘{Label(key)}’ සඳහා yyyy-MM-dd හෝ yyyy-MM-dd HH:mm:ss ආකෘතිය යොදන්න.":$"Use yyyy-MM-dd or yyyy-MM-dd HH:mm:ss for {key}.");
    public void File(string path)
    {
        var f=Text("Attachment",path);Add(Btn("Browse…",()=>f.Text=OpenFile()??f.Text));
    }
    public bool Run(Func<bool>? submit=null,string button="Save")
    {
        if(submit!=null)Footer.Children.Add(Btn(button,()=>{
           try{if(submit())DialogResult=true;}
           catch(CloudException e) when(e.EditCommitted){
               // The transaction already exists in memory. Another submit could duplicate it.
               Error(Sinhala?"වෙනස මතකයේ රැඳී තිබේ. උපස්ථය තවම තහවුරු වී නැහැ. නැවත ඇතුළත් නොකර Drive තත්ත්වය බලන්න.":
                   "The edit is in memory. The Drive backup is unconfirmed. Check the backup status before entering anything again.\n\n"+e.Message);
               DialogResult=false;
           }
           catch(Exception e){error.Text=Message(e.Message);}
        },true));
        Footer.Children.Add(Btn(submit==null?"Close":"Cancel",Close));
        return ShowDialog()==true;
    }
}
