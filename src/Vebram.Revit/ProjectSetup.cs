using System.Text.Json;
using Autodesk.Revit.DB;

namespace Vebram.Revit;

public sealed record SetupSource(string Key,string SourceUniqueId);
public sealed record ProjectSetupRequest(List<SetupSource> Sources,bool AddParameters=true,
 bool CreateAreaSchedule=false,bool CreateUrbanisticView=false,string? TitleType=null,
 bool CreateFirstSheet=false,string? DimensionType=null,int? Scale=null);
public sealed record SetupCheck(string Key,string State,string Title,string Detail,string Action);
public sealed record SetupCandidate(string UniqueId,string Name,string Kind,string? Level,IReadOnlyList<string> Keys);
public sealed record ProjectReadiness(string Schema,string Document,IReadOnlyList<SetupCheck> Checks,IReadOnlyList<SetupCandidate>? Candidates=null);
public sealed record SetupPreview(IReadOnlyList<string> Operations);

/// <summary>The WPF wizard and AI integrations share this API. No geometry, municipal
/// rules, original-view names or source-view annotations are changed by setup.</summary>
public static class ProjectSetup
{
 public static IReadOnlyList<string> SourceKeys(Document doc)
 {
  int count=LegalCatalog.Views(doc).OfType<ViewPlan>().Where(v=>v.ViewType==ViewType.FloorPlan&&v.GenLevel!=null).Select(v=>v.GenLevel.Id).Distinct().Count();
  return Enumerable.Range(1,Math.Max(2,count)).Select(n=>"planta-"+n)
   .Concat(LegalCatalog.ItemsFor(doc).Where(i=>LegalCatalog.IsPlanKey(i.Key)).Select(i=>i.Key)).Distinct()
   .Concat(new[]{"cobertura","situacao","corte-a","corte-b"}).ToList();
 }
 static string TargetName(Deliverable item,View source)=>source is ViewPlan plan&&
  (LegalCatalog.IsPlanKey(item.Key)||item.Key=="cobertura")?
  (item.Key=="cobertura"?"LEGAL - Cobertura — ":"LEGAL - Planta baixa — ")+plan.GenLevel.Name:item.ReferenceName;
 static void Editable(Document doc)
 {
  if(doc.IsFamilyDocument||doc.IsReadOnly||doc.IsWorkshared||doc.PathName.EndsWith(".rte",StringComparison.OrdinalIgnoreCase))
   throw new InvalidOperationException("Abra uma cópia RVT local editável. O assistente não altera templates RTE nem modelos compartilhados.");
 }
 public static ProjectReadiness Inspect(Document doc)
 {
  var checks=new List<SetupCheck>();
  void Add(string key,string state,string title,string detail,string action)=>checks.Add(new(key,state,title,detail,action));
  bool editable=!doc.IsFamilyDocument&&!doc.IsReadOnly&&!doc.IsWorkshared&&!doc.PathName.EndsWith(".rte",StringComparison.OrdinalIgnoreCase);
  Add("documento",editable?"pronto":"bloqueio","Arquivo de trabalho",editable?"Projeto local editável.":"Use uma cópia RVT local editável.","abrir_copia");
  if(doc.IsFamilyDocument)return new("vebram.project-readiness.v1",doc.Title,checks);
  foreach(var issue in ParameterSetup.Check(doc))Add(issue.Key,issue.State,issue.Title,issue.Detail,"parametros");
  var views=LegalCatalog.Views(doc);var sourceKeys=SourceKeys(doc);
  foreach(var key in sourceKeys)
  {
   var item=LegalCatalog.Item(key);var reference=LegalCatalog.Reference(views,item);
   bool classified=reference!=null&&LegalCatalog.IsLegal(reference)&&LegalCatalog.HasRole(reference,item);
   Add(key,reference==null?"configurar":classified?"pronto":"conferir",item.Label,reference==null?
    "Escolha uma vista sua. O assistente criará uma cópia de referência, preservando a original.":
    "Referência disponível: "+reference.Name+(classified?". A geração e o conteúdo ainda precisam ser conferidos.":". Confira sua classificação; o assistente não a substituirá."),"referencias");
  }
  foreach(var key in new[]{"areas","urbanistico"})
  {
   var item=LegalCatalog.Items.First(i=>i.Key==key);var reference=LegalCatalog.Reference(views,item);
   bool valid=reference!=null&&(reference is not ViewSchedule schedule||HasArea(schedule));
   Add(key,valid?"pronto":reference==null?"configurar":"bloqueio",item.Label,valid?"Base disponível; gere o entregável após configurar o projeto.":
    reference==null?"O assistente pode criar uma base vazia, sem inventar dados.":"O quadro existente não tem coluna de área. Confira o quadro; ele não será substituído.","referencias");
  }
  var profile=TemplateCalibration.Read(doc);var titles=TemplateCalibration.TitleTypes(doc);
  var chosen=TemplateCalibration.ResolveTitle(doc,profile.Title);
  Add("carimbo",titles.Count==0?"bloqueio":profile.Title!=null&&chosen==null?"configurar":"pronto","Carimbo",
   titles.Count==0?"Carregue uma família de carimbo do seu escritório.":profile.Title!=null&&chosen==null?
   "O carimbo do perfil não está carregado.":chosen==null?"Há carimbos carregados. Escolha qual usar nas folhas novas.":chosen.FamilyName+" · "+chosen.Name,"carimbo");
  bool sheet=StampData.LegalSheetsOf(doc).Any(s=>new FilteredElementCollector(doc,s.Id).OfCategory(BuiltInCategory.OST_TitleBlocks).WhereElementIsNotElementType().Any());
  Add("folha",sheet?"pronto":"configurar","Folha de referência",sheet?"Há folha LEG com carimbo.":"Escolha o carimbo e crie a primeira LEG. Folhas existentes não serão substituídas.","carimbo");
  var prefs=LegalPreferenceStore.Read(doc);
  bool dimension=prefs.DimensionType!=null&&doc.GetElement(prefs.DimensionType) is DimensionType d&&d.StyleType==DimensionStyleType.Linear;
  Add("cotas",dimension?"pronto":"conferir","Estilo de cotas",dimension?"Estilo escolhido nas preferências.":"Escolha seu estilo e confira se a unidade é m, cm ou mm. O padrão do gerador continua disponível.","preferencias");
  var floors=new FilteredElementCollector(doc).OfClass(typeof(Floor)).Cast<Floor>().ToList();
  foreach(var group in floors.GroupBy(f=>f.LevelId))
  {
   var types=group.Select(f=>doc.GetElement(f.GetTypeId())!.Name).Distinct().ToList();
   bool finish=types.Any(n=>{var cls=profile.Floors.GetValueOrDefault(n)??MemoryAreas.SuggestFloorClass(n);return cls!=""&&cls is not ("estrutura" or "ignorar");});
   Add("pisos/"+group.Key.Value,finish?"conferir":"configurar","Pisos — "+doc.GetElement(group.Key).Name,
    finish?"Há classes de acabamento. Confira as sugestões no calibrador.":"Nenhum acabamento classificado neste nível; pode haver apenas laje estrutural. Não será inventado piso.","calibrador");
  }
  if(floors.Count==0)Add("pisos","configurar","Pisos do modelo","Não há pisos modelados. Preparar o template não cria a casa.","modelagem");
  var registration=ProjectRegistrationStore.Read(doc);
  Add("urbanismo","conferir","Lote e legislação",registration.Profile==null?"Cadastre o lote e informe um perfil municipal com as fontes. Limites ausentes ficam a verificar.":
   "Há perfil municipal associado. Confira fonte, validade e adequação ao lote; nenhuma aprovação legal é automática.","cadastro");
  Add("geracao","informacao","Próxima etapa","Referências prontas não significam desenhos gerados ou aprovados. Fachadas e memória são criadas pelos próprios geradores; cortes exigem as fontes escolhidas.","preparar");
  var candidates=new List<SetupCandidate>();
  foreach(var view in views.Where(v=>v is ViewPlan or ViewSection&&v.GetPrimaryViewId()==ElementId.InvalidElementId&&v.CanViewBeDuplicated(ViewDuplicateOption.Duplicate)))
  {
   var keys=sourceKeys.Where(k=>LegalCatalog.Compatible(view,LegalCatalog.Item(k))).ToList();
   if(keys.Count>0)candidates.Add(new(view.UniqueId,view.Name,view.ViewType.ToString(),view.GenLevel?.Name,keys));
  }
  candidates.AddRange(titles.Select(t=>new SetupCandidate(t.UniqueId,t.FamilyName+" · "+t.Name,"carimbo",null,["carimbo"])));
  candidates.AddRange(new FilteredElementCollector(doc).OfClass(typeof(DimensionType)).Cast<DimensionType>().Where(t=>t.StyleType==DimensionStyleType.Linear)
   .Select(t=>new SetupCandidate(t.UniqueId,t.Name+" · "+LegalPreferenceStore.UnitLabel(doc,t),"cota",null,["cotas"])));
  return new("vebram.project-readiness.v1",doc.Title,checks,candidates);
 }
 public static string Json(ProjectReadiness report)=>JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true});
 static bool HasArea(ViewSchedule schedule)=>Enumerable.Range(0,schedule.Definition.GetFieldCount())
  .Any(i=>schedule.Definition.GetField(i).ParameterId.Value==(long)BuiltInParameter.ROOM_AREA);
 public static SetupPreview Preview(Document doc,ProjectSetupRequest request)
 {
  Editable(doc);
  var sourceKeys=SourceKeys(doc);
  if(request.Sources==null||request.Sources.Any(s=>s==null||!sourceKeys.Contains(s.Key)||string.IsNullOrWhiteSpace(s.SourceUniqueId))||request.Sources.Select(s=>s.Key).Distinct().Count()!=request.Sources.Count)
   throw new InvalidOperationException("Confira as referências: função desconhecida ou repetida.");
  var operations=new List<string>();var all=LegalCatalog.Views(doc);
  var parameters=ParameterSetup.Check(doc);
  if(parameters.Any(p=>p.State=="bloqueio"))throw new InvalidOperationException(string.Join("\n",parameters.Where(p=>p.State=="bloqueio").Select(p=>p.Detail)));
  bool needsParameters=request.Sources.Count>0||request.CreateAreaSchedule||request.CreateUrbanisticView||request.CreateFirstSheet;
  if(needsParameters&&!request.AddParameters&&parameters.Any(p=>p.State!="pronto"))
   throw new InvalidOperationException("Marque a preparação dos parâmetros de classificação antes de criar as referências.");
  if(request.AddParameters&&parameters.Any(p=>p.State!="pronto"))operations.Add("Adicionar os parâmetros de classificação do VEBRAM, sem preencher dados do cliente ou índices.");
  var levels=new HashSet<ElementId>();
  foreach(var source in request.Sources)
  {
   var item=LegalCatalog.Item(source.Key);
   var view=doc.GetElement(source.SourceUniqueId) as View;
   if(view==null||view.IsTemplate||!LegalCatalog.Compatible(view,item)||view.GetPrimaryViewId()!=ElementId.InvalidElementId||!view.CanViewBeDuplicated(ViewDuplicateOption.Duplicate))
    throw new InvalidOperationException(item.Label+": escolha uma vista independente compatível.");
   if(source.Key.StartsWith("planta-")&&view is ViewPlan plan&&!levels.Add(plan.GenLevel.Id))
    throw new InvalidOperationException("Escolha pavimentos diferentes para as duas plantas.");
   var existing=LegalCatalog.Reference(all,item);
   if(existing is ViewPlan old&&view is ViewPlan input&&old.GenLevel.Id!=input.GenLevel.Id)
    throw new InvalidOperationException(item.Label+": a referência existente pertence a outro nível. Ela foi preservada; revise a migração.");
   if(LegalCatalog.IsPlanKey(source.Key)&&view is ViewPlan selected&&LegalCatalog.ItemsFor(doc).Where(i=>LegalCatalog.IsPlanKey(i.Key)&&i.Key!=source.Key)
    .Select(i=>LegalCatalog.Reference(all,i)).OfType<ViewPlan>().Any(p=>p.GenLevel.Id==selected.GenLevel.Id))
    throw new InvalidOperationException("Já há uma referência de planta para "+selected.GenLevel.Name+". Ela foi preservada; escolha outro pavimento.");
   if(existing==null&&all.Any(v=>LegalCatalog.Same(v.Name,TargetName(item,view))))throw new InvalidOperationException("Nome ocupado por vista incompatível: "+TargetName(item,view));
   operations.Add(existing==null?"Criar referência de "+item.Label+" a partir de “"+view.Name+"”; original preservada.":"Manter a referência existente: "+existing.Name+".");
  }
  void NewReference(string key,bool selected,ViewFamily family)
  {
   if(!selected)return;var item=LegalCatalog.Items.First(i=>i.Key==key);var existing=LegalCatalog.Reference(all,item);
   if(existing is ViewSchedule schedule&&!HasArea(schedule))throw new InvalidOperationException("O Q04 existente não tem coluna de área. Confira-o antes de continuar.");
   if(existing==null&&all.Any(v=>LegalCatalog.Same(v.Name,item.ReferenceName)))throw new InvalidOperationException("Nome ocupado: "+item.ReferenceName);
   if(existing==null&&family==ViewFamily.Drafting&&!new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().Any(t=>t.ViewFamily==family))throw new InvalidOperationException("Carregue um tipo de vista de desenho para o quadro urbanístico.");
   operations.Add(existing==null?"Criar base de "+item.Label+"; sem áreas ou limites inventados.":"Manter "+existing.Name+".");
  }
  NewReference("areas",request.CreateAreaSchedule,ViewFamily.Schedule);NewReference("urbanistico",request.CreateUrbanisticView,ViewFamily.Drafting);
  if(request.TitleType!=null&&!(doc.GetElement(request.TitleType) is FamilySymbol symbol&&symbol.Category?.Id.Value==(long)BuiltInCategory.OST_TitleBlocks))throw new InvalidOperationException("Escolha um tipo de carimbo carregado neste projeto.");
  if(request.TitleType!=null)operations.Add("Usar o carimbo escolhido para folhas novas; folhas existentes preservadas.");
  if(request.CreateFirstSheet&&!StampData.LegalSheetsOf(doc).Any())
  {
   if(request.TitleType==null)throw new InvalidOperationException("Escolha o carimbo para criar a primeira folha.");
   if(new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().Any(s=>s.SheetNumber=="LEG-01"))throw new InvalidOperationException("LEG-01 já existe; confira sua classificação.");
   operations.Add("Criar LEG-01 com o carimbo escolhido, sem inventar dados cadastrais.");
  }
  if(request.DimensionType!=null&&!(doc.GetElement(request.DimensionType) is DimensionType dimension&&dimension.StyleType==DimensionStyleType.Linear))throw new InvalidOperationException("Escolha um estilo de cota linear deste projeto.");
  if(request.Scale.HasValue&&request.Scale is not (50 or 100 or 200))throw new InvalidOperationException("Escolha 1:50, 1:100 ou 1:200.");
  if(request.DimensionType!=null||request.Scale.HasValue)operations.Add("Salvar estilo de cota e escala para as próximas gerações; vistas existentes preservadas.");
  return new(operations);
 }
 public static ProjectReadiness Apply(Document doc,ProjectSetupRequest request)
 {
  Preview(doc,request);
  using var tx=new Transaction(doc,"VEBRAM — preparar meu template");tx.Start();
  try
  {
   if(request.AddParameters)ParameterSetup.Bind(doc);
   foreach(var input in request.Sources)
   {
    var item=LegalCatalog.Item(input.Key);
    if(LegalCatalog.Reference(LegalCatalog.Views(doc),item)!=null)continue;
    var source=(View)doc.GetElement(input.SourceUniqueId);
    var copy=(View)doc.GetElement(source.Duplicate(ViewDuplicateOption.Duplicate));
    copy.ViewTemplateId=ElementId.InvalidElementId;copy.Name=TargetName(item,source);
    // Duplicate can copy extensible storage even without detailing. Generated
    // state belongs to the source's annotations, never to this clean reference.
    foreach(var id in copy.GetEntitySchemaGuids().ToList())
     if(Autodesk.Revit.DB.ExtensibleStorage.Schema.Lookup(id)?.SchemaName.StartsWith("Vebram",StringComparison.OrdinalIgnoreCase)==true)copy.DeleteEntity(Autodesk.Revit.DB.ExtensibleStorage.Schema.Lookup(id));
    Classify(copy,item.Role);Ownership.Write(copy,"legal-v02/"+item.Key,source.UniqueId);
   }
   if(request.CreateAreaSchedule&&LegalCatalog.Reference(LegalCatalog.Views(doc),LegalCatalog.Items.First(i=>i.Key=="areas"))==null)
   {
    var schedule=ViewSchedule.CreateSchedule(doc,new ElementId(BuiltInCategory.OST_Rooms));
    schedule.Name=LegalCatalog.Items.First(i=>i.Key=="areas").ReferenceName;
    foreach(var parameter in new[]{BuiltInParameter.ROOM_NUMBER,BuiltInParameter.ROOM_NAME,BuiltInParameter.ROOM_AREA,BuiltInParameter.ROOM_LEVEL_ID})
    {
     var field=schedule.Definition.GetSchedulableFields().FirstOrDefault(f=>f.ParameterId.Value==(long)parameter)??throw new InvalidOperationException("Campo de ambiente indisponível: "+parameter);
     schedule.Definition.AddField(field);
    }
    Ownership.Write(schedule,"legal-v02/areas","");
   }
   if(request.CreateUrbanisticView&&LegalCatalog.Reference(LegalCatalog.Views(doc),LegalCatalog.Items.First(i=>i.Key=="urbanistico"))==null)
   {
    var type=new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().First(t=>t.ViewFamily==ViewFamily.Drafting);
    var draft=ViewDrafting.Create(doc,type.Id);draft.Name=LegalCatalog.Items.First(i=>i.Key=="urbanistico").ReferenceName;Classify(draft,"QUADROS");
   }
   if(request.TitleType!=null)
   {
    var type=(FamilySymbol)doc.GetElement(request.TitleType);var profile=TemplateCalibration.Read(doc);
    TemplateCalibration.Save(doc,profile with{Title=new(type.FamilyName,type.Name)});
    if(request.CreateFirstSheet&&!StampData.LegalSheetsOf(doc).Any())
    {
     var sheet=ViewSheet.Create(doc,type.Id);sheet.SheetNumber="LEG-01";sheet.Name="Projeto legal";Classify(sheet,"FOLHAS");
    }
   }
   if(request.DimensionType!=null||request.Scale.HasValue)
   {
    var previous=LegalPreferenceStore.Read(doc);
    LegalPreferenceStore.Save(doc,previous with{DimensionType=request.DimensionType??previous.DimensionType,Scale=request.Scale??previous.Scale});
   }
   if(tx.Commit()!=TransactionStatus.Committed)throw new InvalidOperationException("O Revit reverteu a preparação. Confira os avisos.");
  }
  catch{if(tx.GetStatus()==TransactionStatus.Started)tx.RollBack();throw;}
  return Inspect(doc);
 }
 static void Classify(View view,string role)
 {
  foreach(var pair in new[]{(LegalCatalog.StageId,LegalCatalog.Stage),(LegalCatalog.FunctionId,role)})
  {
   var p=view.get_Parameter(pair.Item1);
   if(p==null||p.IsReadOnly)throw new InvalidOperationException("Não foi possível classificar a nova referência. Nenhuma referência foi mantida.");
   p.Set(pair.Item2);
  }
 }
}
