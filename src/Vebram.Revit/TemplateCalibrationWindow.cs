using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Microsoft.Win32;
using ComboBox=System.Windows.Controls.ComboBox;
using Grid=System.Windows.Controls.Grid;

namespace Vebram.Revit;

[Transaction(TransactionMode.Manual)]
public sealed class TemplateCalibrationCommand:IExternalCommand
{
 public Result Execute(ExternalCommandData data,ref string message,ElementSet elements)
 {
  try
  {
   var doc=data.Application.ActiveUIDocument?.Document;
   if(doc==null||doc.IsFamilyDocument||doc.IsReadOnly||doc.PathName.EndsWith(".rte",StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("Abra um projeto RVT editável para calibrar.");
   var window=new TemplateCalibrationWindow(doc);
   new WindowInteropHelper(window).Owner=data.Application.MainWindowHandle;
   if(window.ShowDialog()!=true||window.Profile==null)return Result.Cancelled;
   using var tx=new Autodesk.Revit.DB.Transaction(doc,"VEBRAM — calibrar template");
   tx.Start();
   TemplateCalibration.Save(doc,window.Profile);
   if(tx.Commit()!=TransactionStatus.Committed)throw new InvalidOperationException("O Revit não salvou a configuração do perfil.");
   return Result.Succeeded;
  }
  catch(Exception ex){message=ex.Message;return Result.Failed;}
 }
}

internal sealed class TemplateCalibrationWindow:Window
{
 sealed record Choice<T>(string Label,T Value){public override string ToString()=>Label;}
 internal TemplateProfile? Profile{get;private set;}

 internal TemplateCalibrationWindow(Document doc)
 {
  Title="VEBRAM — Calibrar template";Width=Math.Min(900,SystemParameters.WorkArea.Width-40);
  Height=Math.Min(735,SystemParameters.WorkArea.Height-40);WindowStartupLocation=WindowStartupLocation.CenterOwner;
  var layout=new DockPanel{Margin=new Thickness(22)};
  Content=layout;
  var heading=new StackPanel{Margin=new Thickness(0,0,0,12)};
  DockPanel.SetDock(heading,Dock.Top);layout.Children.Add(heading);
  heading.Children.Add(new TextBlock{Text="Calibrar template",FontSize=25,FontWeight=FontWeights.SemiBold});
  heading.Children.Add(Explanation("Use os nomes e as famílias do seu escritório. Salve as escolhas neste projeto ou exporte um perfil para reutilizar."));
  var footer=new DockPanel{Margin=new Thickness(0,12,0,0)};
  DockPanel.SetDock(footer,Dock.Bottom);layout.Children.Add(footer);
  var actions=new StackPanel{Orientation=Orientation.Horizontal};
  DockPanel.SetDock(actions,Dock.Right);footer.Children.Add(actions);
  Button Action(string title)
  {
   var button=new Button{Content=title,Padding=new Thickness(9,6,9,6),Margin=new Thickness(4,0,0,0)};
   actions.Children.Add(button);
   return button;
  }
  var import=Action("Importar perfil");
  var export=Action("Exportar perfil");
  var cancel=Action("Cancelar");cancel.IsCancel=true;
  var save=Action("Salvar neste projeto");save.IsDefault=true;
  var status=Explanation("");
  footer.Children.Add(status);
  var tabs=new TabControl();
  layout.Children.Add(tabs);
  StackPanel Tab(string label)
  {
   var panel=new StackPanel{Margin=new Thickness(14,10,14,12)};
   tabs.Items.Add(new TabItem{Header=label,Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
   return panel;
  }
  var floorTab=Tab("Pisos da memória");
  floorTab.Children.Add(Explanation("O Revit já identifica quais tipos são pisos. Confira o uso de cada um para colorir e somar as áreas na memória gráfica."));
  var used=new FilteredElementCollector(doc).OfClass(typeof(Floor)).Cast<Floor>().GroupBy(f=>f.GetTypeId())
   .ToDictionary(g=>g.Key,g=>g.Count());
  var floorRows=new Dictionary<string,(ComboBox Picker,List<Choice<string>> Options)>();
  foreach(var type in new FilteredElementCollector(doc).OfClass(typeof(FloorType)).Cast<FloorType>()
   .OrderByDescending(t=>used.ContainsKey(t.Id)).ThenBy(t=>t.Name))
  {
   string suggestion=MemoryAreas.SuggestFloorClass(type.Name);
   var options=new List<Choice<string>>{new(suggestion==""?"Automático · sem sugestão":
    "Automático · "+MemoryAreas.CalibrationClasses[suggestion],"")};
   options.AddRange(MemoryAreas.CalibrationClasses.Select(c=>new Choice<string>(c.Value,c.Key)));
   var count=used.GetValueOrDefault(type.Id);
   var label=count==0?type.Name:type.Name+" · "+count+" no modelo";
   var picker=Row(floorTab,label);
   floorRows[type.Name]=(picker,options);
  }
  if(floorRows.Count==0)floorTab.Children.Add(Explanation("Este projeto ainda não tem tipos de piso."));

  var stampTab=Tab("Carimbo");
  stampTab.Children.Add(Explanation("Escolha uma família de carimbo já carregada pelo Revit. Ela será a opção inicial para novas folhas no organizador. O formato e a posição das vistas continuam ajustáveis pela prévia."));
  var titlePicker=Row(stampTab,"Carimbo para folhas novas");
  var titles=new List<Choice<CalibratedTitle?>>{new("Herdar o carimbo da folha de referência",null)};
  titles.AddRange(TemplateCalibration.TitleTypes(doc).Select(t=>new Choice<CalibratedTitle?>(t.FamilyName+" · "+t.Name,new(t.FamilyName,t.Name))));
  stampTab.Children.Add(Explanation("Associe os campos de texto que os rótulos do seu carimbo já usam. A associação pode apontar para Informações do projeto ou para um parâmetro da folha. A coluna de revisão e o rótulo de número da família continuam definidos pela própria família."));
  var sample=StampData.LegalSheetsOf(doc).FirstOrDefault()??new FilteredElementCollector(doc).OfClass(typeof(ViewSheet))
   .Cast<ViewSheet>().FirstOrDefault(s=>!s.IsPlaceholder);
  var stampOptions=new List<Choice<CalibratedField?>>{new("Usar o parâmetro padrão do Revit",null)};
  void ListFields(Element? holder,string owner,string caption)
  {
   if(holder==null)return;
   var options=holder.Parameters.Cast<Parameter>().Where(TemplateCalibration.WritableText)
    .GroupBy(TemplateCalibration.ParameterKey).Where(g=>g.Count()==1)
    .Select(g=>new Choice<CalibratedField?>(caption+" · "+g.Single().Definition.Name,new(owner,g.Key)))
    .OrderBy(c=>c.Label,StringComparer.CurrentCultureIgnoreCase);
   stampOptions.AddRange(options);
  }
  ListFields(doc.ProjectInformation,"projeto","Projeto");
  ListFields(sample,"folha","Folha");
  var stampRows=StampData.Fields.ToDictionary(f=>f.Key,f=>Row(stampTab,f.Label));
  TemplateProfile loaded=TemplateProfile.Empty();

  void Load(TemplateProfile profile)
  {
   loaded=profile;
   foreach(var row in floorRows)
   {
    row.Value.Picker.ItemsSource=row.Value.Options;
    row.Value.Picker.SelectedItem=row.Value.Options.FirstOrDefault(c=>c.Value==profile.Floors.GetValueOrDefault(row.Key))??row.Value.Options[0];
   }
   var available=titles.ToList();
   if(profile.Title is {} stamp&&!available.Any(t=>t.Value==stamp))
    available.Add(new("Indisponível · "+stamp.Family+" · "+stamp.Type,stamp));
   titlePicker.ItemsSource=available;
   titlePicker.SelectedItem=available.First(c=>c.Value==profile.Title);
   foreach(var row in stampRows)
   {
    var options=stampOptions.ToList();
    var mapped=profile.StampFields.GetValueOrDefault(row.Key);
    if(mapped!=null&&!options.Any(c=>c.Value==mapped))
     options.Add(new("Parâmetro calibrado não disponível neste projeto",mapped));
    row.Value.ItemsSource=options;
    row.Value.SelectedItem=options.First(c=>c.Value==mapped);
   }
   int missing=profile.Floors.Keys.Count(k=>!floorRows.ContainsKey(k));
   status.Text=missing>0?$"{missing} tipo(s) do perfil não existem neste projeto.":"";
  }
  TemplateProfile Collect()
  {
   var floors=new Dictionary<string,string>(loaded.Floors);
   var fields=new Dictionary<string,CalibratedField>();
   foreach(var row in floorRows)
   {
    var choice=((Choice<string>)row.Value.Picker.SelectedItem).Value;
    if(choice.Length==0)floors.Remove(row.Key);else floors[row.Key]=choice;
   }
   foreach(var row in stampRows)
    if(row.Value.SelectedItem is Choice<CalibratedField?> {Value:{} field})fields[row.Key]=field;
   var result=new TemplateProfile(floors,((Choice<CalibratedTitle?>)titlePicker.SelectedItem).Value,fields);
   var actualFields=StampData.Fields.Select(f=>fields.GetValueOrDefault(f.Key)??
     new CalibratedField(f.Project?"projeto":"folha","builtin:"+((long)f.Parameter).ToString(System.Globalization.CultureInfo.InvariantCulture)));
   if(actualFields.Distinct().Count()!=StampData.Fields.Length)throw new InvalidOperationException("Selecione um parâmetro diferente para cada campo do carimbo.");
   return result;
  }
  void Handle(Action action)
  {
   try{action();}
   catch(Exception ex){status.Text=ex.Message;}
  }
  import.Click+=(_,_)=>Handle(()=>
  {
   var picker=new OpenFileDialog{Filter="Perfil VEBRAM (*.json)|*.json",CheckFileExists=true};
   if(picker.ShowDialog(this)==true)Load(TemplateCalibration.Parse(File.ReadAllText(picker.FileName)));
  });
  export.Click+=(_,_)=>Handle(()=>
  {
   var profile=Collect();
   var picker=new SaveFileDialog{Filter="Perfil VEBRAM (*.json)|*.json",DefaultExt=".json",FileName="perfil-vebram.json"};
   if(picker.ShowDialog(this)!=true)return;
   File.WriteAllText(picker.FileName,TemplateCalibration.Json(profile));
   status.Text="Perfil exportado.";
  });
  save.Click+=(_,_)=>Handle(()=>{Profile=Collect();DialogResult=true;});
  Load(TemplateCalibration.Read(doc));
 }

 static TextBlock Explanation(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap,
  Foreground=Brushes.DimGray,Margin=new Thickness(0,5,0,8)};
 static ComboBox Row(StackPanel parent,string label)
 {
  var row=new Grid{Margin=new Thickness(0,3,3,3)};
  row.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
  row.ColumnDefinitions.Add(new(){Width=new GridLength(1.1,GridUnitType.Star)});
  row.Children.Add(new TextBlock{Text=label,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center,
   Margin=new Thickness(0,0,12,0)});
  var picker=new ComboBox{MinHeight=29,MaxDropDownHeight=320};
  Grid.SetColumn(picker,1);row.Children.Add(picker);parent.Children.Add(row);
  return picker;
 }
}
