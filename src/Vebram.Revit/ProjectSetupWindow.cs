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
public sealed class ProjectSetupCommand:IExternalCommand
{
 public Result Execute(ExternalCommandData data,ref string message,ElementSet elements)
 {
  try
  {
   var doc=data.Application.ActiveUIDocument?.Document;
   if(doc==null||doc.IsFamilyDocument)throw new InvalidOperationException("Abra um projeto RVT para conferir a preparação.");
   var window=new ProjectSetupWindow(doc);
   new WindowInteropHelper(window).Owner=data.Application.MainWindowHandle;window.ShowDialog();
   return Result.Succeeded;
  }
  catch(Exception ex){message=ex.Message;return Result.Failed;}
 }
}

internal sealed class ProjectSetupWindow:Window
{
 sealed record Choice(string Id,string Label){public override string ToString()=>Label;}
 internal ProjectSetupWindow(Document doc)
 {
  Title="VEBRAM — Preparar meu template";Width=Math.Min(980,SystemParameters.WorkArea.Width-40);
  Height=Math.Min(810,SystemParameters.WorkArea.Height-40);WindowStartupLocation=WindowStartupLocation.CenterOwner;
  var root=new DockPanel{Margin=new Thickness(22)};Content=root;
  var header=new StackPanel{Margin=new Thickness(0,0,0,12)};DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
  header.Children.Add(new TextBlock{Text="Prepare seu projeto para o VEBRAM",FontSize=25,FontWeight=FontWeights.SemiBold});
  header.Children.Add(Note("Use as vistas e o carimbo do seu escritório. Confira as pendências, escolha as fontes e veja o que será criado antes de aplicar. As vistas originais serão preservadas."));
  var footer=new StackPanel{Margin=new Thickness(0,10,0,0)};DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
  var status=Note("");footer.Children.Add(status);
  var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};footer.Children.Add(buttons);
  Button Button(string label){var button=new Button{Content=label,Padding=new Thickness(10,7,10,7),Margin=new Thickness(5,0,0,0)};buttons.Children.Add(button);return button;}
  var export=Button("Salvar diagnóstico");var calibrate=Button("Pisos e carimbo");var preview=Button("Ver o que será feito");var apply=Button("Aplicar preparação");var close=Button("Fechar");close.IsCancel=true;
  var tabs=new TabControl();root.Children.Add(tabs);
  StackPanel Tab(string label){var panel=new StackPanel{Margin=new Thickness(14)};tabs.Items.Add(new TabItem{Header=label,Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});return panel;}
  var checklist=Tab("1 · Conferir");var sources=Tab("2 · Escolher referências");var styles=Tab("3 · Carimbo e cotas");
  var bind=new CheckBox{Content="Preparar os parâmetros de classificação necessários",IsChecked=true,Margin=new Thickness(0,5,0,10)};sources.Children.Add(bind);
  sources.Children.Add(Note("Escolha fontes apenas para as referências que faltam. Será criada uma cópia sem detalhamento da vista escolhida; suas anotações originais permanecem na fonte. Referências existentes são mantidas."));
  var sourceRows=new Dictionary<string,ComboBox>();var all=LegalCatalog.Views(doc);
  foreach(var key in ProjectSetup.SourceKeys)
  {
   var item=LegalCatalog.Items.First(i=>i.Key==key);
   var choices=new List<Choice>{new("","Não criar / manter existente")};
   choices.AddRange(all.Where(v=>LegalCatalog.Compatible(v,item)&&v.GetPrimaryViewId()==ElementId.InvalidElementId&&v.CanViewBeDuplicated(ViewDuplicateOption.Duplicate))
    .OrderBy(v=>v.GenLevel?.Elevation??0).ThenBy(v=>v.Name).Select(v=>new Choice(v.UniqueId,v.Name+(v.GenLevel==null?"":" · "+v.GenLevel.Name))));
   var row=Row(sources,item.Label);row.ItemsSource=choices;row.SelectedIndex=0;sourceRows[key]=row;
   if(LegalCatalog.Reference(all,item) is {} existing)sources.Children.Add(Note("Já disponível: "+existing.Name));
  }
  var areas=new CheckBox{Content="Criar a base do Q04 se estiver ausente (número, nome, área e nível dos ambientes)",IsChecked=true,Margin=new Thickness(0,12,0,6)};sources.Children.Add(areas);
  var urban=new CheckBox{Content="Criar a vista-base do quadro urbanístico se estiver ausente",IsChecked=true,Margin=new Thickness(0,5,0,6)};sources.Children.Add(urban);
  sources.Children.Add(Note("Esta etapa não desenha a casa nem define lote ou legislação. Depois, use Preparar entregáveis para gerar os desenhos e confirmar os dados. Hoje as plantas legais têm duas referências de pavimento; projetos com mais pavimentos ainda exigem ampliação desse módulo."));

  styles.Children.Add(Note("O carimbo escolhido vale para folhas novas. Confira seus rótulos, margens e espaços na prévia do organizador. Você pode classificar os pisos e associar os campos no botão Pisos e carimbo."));
  var profile=TemplateCalibration.Read(doc);var preferred=TemplateCalibration.ResolveTitle(doc,profile.Title);
  var titles=new List<Choice>{new("","Manter a escolha atual")};titles.AddRange(TemplateCalibration.TitleTypes(doc).Select(t=>new Choice(t.UniqueId,t.FamilyName+" · "+t.Name)));
  var title=Row(styles,"Carimbo para folhas novas");title.ItemsSource=titles;title.SelectedItem=titles.FirstOrDefault(c=>c.Id==preferred?.UniqueId)??titles[0];
  var sheet=new CheckBox{Content="Criar a primeira LEG com esse carimbo, se ainda não houver folha LEG",IsChecked=!StampData.LegalSheetsOf(doc).Any(),Margin=new Thickness(0,10,0,16)};styles.Children.Add(sheet);
  var prefs=LegalPreferenceStore.Read(doc);
  var dimensions=new List<Choice>{new("","Manter a configuração atual")};dimensions.AddRange(new FilteredElementCollector(doc).OfClass(typeof(DimensionType)).Cast<DimensionType>().Where(t=>t.StyleType==DimensionStyleType.Linear)
   .OrderBy(t=>t.Name).Select(t=>new Choice(t.UniqueId,t.Name+" · "+LegalPreferenceStore.UnitLabel(doc,t))));
  var dimension=Row(styles,"Estilo das cotas geradas");dimension.ItemsSource=dimensions;dimension.SelectedItem=dimensions.FirstOrDefault(c=>c.Id==prefs.DimensionType)??dimensions[0];
  var scale=Row(styles,"Escala das próximas gerações");scale.ItemsSource=new[]{"Manter","1:50","1:100","1:200"};scale.SelectedIndex=0;
  styles.Children.Add(Note("A unidade acompanha o estilo escolhido. Vistas já geradas não são redimensionadas ao aplicar esta preparação. O cadastro do lote e o perfil municipal são preenchidos em Cadastrar projeto e Biblioteca municipal, com suas fontes."));
  ProjectSetupRequest Request()
  {
   string? Id(ComboBox box)=>box.SelectedItem is Choice {Id:var id}&&id.Length>0?id:null;
   var selected=sourceRows.Where(p=>Id(p.Value)!=null).Select(p=>new SetupSource(p.Key,Id(p.Value)!)).ToList();
   return new(selected,bind.IsChecked==true,areas.IsChecked==true,urban.IsChecked==true,Id(title),sheet.IsChecked==true,Id(dimension),
    scale.SelectedIndex==0?null:int.Parse(((string)scale.SelectedItem)[2..]));
  }
  void Refresh()
  {
   checklist.Children.Clear();var report=ProjectSetup.Inspect(doc);
   int pending=report.Checks.Count(c=>c.State is "bloqueio" or "configurar");
   checklist.Children.Add(Note(pending+" item(ns) precisam de preparação. Os itens para conferir dependem das escolhas do projetista. Este diagnóstico não aprova desenhos ou legislação."));
   foreach(var check in report.Checks)
   {
    var panel=new StackPanel{Margin=new Thickness(10)};
    panel.Children.Add(new TextBlock{Text=check.Title+" · "+check.State,FontWeight=FontWeights.SemiBold,Foreground=check.State=="pronto"?Brushes.Teal:check.State=="bloqueio"?Brushes.Firebrick:Brushes.DarkSlateGray});
    panel.Children.Add(Note(check.Detail));checklist.Children.Add(new Border{Child=panel,BorderBrush=Brushes.LightGray,BorderThickness=new Thickness(0,0,0,1)});
   }
  }
  void Handle(Action action){try{action();}catch(Exception ex){status.Text=ex.Message;}}
  preview.Click+=(_,_)=>Handle(()=>
  {
   var plan=ProjectSetup.Preview(doc,Request());
   var text=plan.Operations.Count==0?"Nenhuma alteração solicitada.":string.Join("\n\n",plan.Operations);
   var dialog=new Window{Title="VEBRAM — conferir preparação",Owner=this,Width=720,Height=500,WindowStartupLocation=WindowStartupLocation.CenterOwner,
    Content=new System.Windows.Controls.TextBox{Text=text,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(20)}};
   dialog.ShowDialog();
  });
  apply.Click+=(_,_)=>Handle(()=>{ProjectSetup.Apply(doc,Request());Refresh();status.Text="Preparação aplicada. Salve o RVT para manter as escolhas. Confira as pendências e gere os entregáveis.";tabs.SelectedIndex=0;});
  export.Click+=(_,_)=>Handle(()=>
  {
   var file=new SaveFileDialog{Filter="Diagnóstico VEBRAM (*.json)|*.json",FileName="preparacao-vebram.json"};
   if(file.ShowDialog(this)==true){File.WriteAllText(file.FileName,ProjectSetup.Json(ProjectSetup.Inspect(doc)));status.Text="Diagnóstico salvo. Ele pode orientar a configuração manual ou por IA.";}
  });
  calibrate.Click+=(_,_)=>Handle(()=>
  {
   var dialog=new TemplateCalibrationWindow(doc){Owner=this};
   if(dialog.ShowDialog()==true&&dialog.Profile!=null)
   {
    using var tx=new Autodesk.Revit.DB.Transaction(doc,"VEBRAM — calibrar template");tx.Start();TemplateCalibration.Save(doc,dialog.Profile);
    if(tx.Commit()!=TransactionStatus.Committed)throw new InvalidOperationException("O Revit reverteu a calibração.");
    // Do not overwrite a choice made in the child window with a stale selection.
    var current=TemplateCalibration.ResolveTitle(doc,dialog.Profile.Title);
    title.SelectedItem=titles.FirstOrDefault(c=>c.Id==current?.UniqueId)??titles[0];Refresh();
   }
  });
  Refresh();
 }
 static TextBlock Note(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap,Foreground=Brushes.DimGray,Margin=new Thickness(0,5,0,8)};
 static ComboBox Row(StackPanel parent,string label)
 {
  var grid=new Grid{Margin=new Thickness(0,5,0,5)};grid.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});grid.ColumnDefinitions.Add(new(){Width=new GridLength(1.5,GridUnitType.Star)});
  grid.Children.Add(new TextBlock{Text=label,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)});
  var box=new ComboBox{MinHeight=31,MaxDropDownHeight=320};Grid.SetColumn(box,1);grid.Children.Add(box);parent.Children.Add(grid);return box;
 }
}
