using Autodesk.Revit.DB;
namespace Vebram.Revit;

public sealed record PlannerItem(string Key,string Label,long ViewId,bool Schedule,long? CurrentSheetId);
public sealed record PlannerZone(string Key,string Label,LegalPaperRect Rect,bool Writable=true);
public sealed record PlannerDrawing(long ViewId,string Label,int Scale,LegalPaperRect Rect,string Zone="desenhos");
public sealed record PlannerPage(string Number,string Name,bool IsNew,LegalPaperRect Area,List<PlannerDrawing> Drawings,List<LegalPaperRect> Obstacles,LegalPaperRect? SheetBounds=null,List<PlannerZone>? Zones=null,List<string>? Notes=null,string? LayoutKey=null,long? FormatSymbolId=null);
public sealed record SheetPlan(string Profile,List<long> ViewIds,List<PlannerPage> Pages,List<string> Warnings,bool Optimize=true,List<string>? ReservedSheets=null,Dictionary<long,int>? ScaleOverrides=null,List<PlannerMove>? Moves=null,bool ManualLayout=false);

public sealed record PlannerMove(long ViewId,string TargetPage,double X,double Y,long? SwapWith=null);

/// <summary>Preview and apply run the same native measurement/layout, atomically. Preview always rolls back.</summary>
public static partial class SheetPlanner
{
 public static List<ViewSheet> Sheets(Document doc)=>new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().Where(LegalSheets.IsLegalSheet).OrderBy(s=>s.SheetNumber,StringComparer.Ordinal).ToList();
 public static List<PlannerItem> Items(Document doc)
 {
  var views=LegalCatalog.Views(doc);var placements=new FilteredElementCollector(doc).OfClass(typeof(Viewport)).Cast<Viewport>().ToList();var schedules=new FilteredElementCollector(doc).OfClass(typeof(ScheduleSheetInstance)).Cast<ScheduleSheetInstance>().ToList();var result=new List<PlannerItem>();
  foreach(var entry in LegalCatalog.ItemsFor(doc))
  {
   var view=LegalCatalog.Reference(views,entry);if(view==null||!LegalCatalog.IsLegal(view)||result.Any(i=>i.ViewId==view.Id.Value))continue;
   if(entry.Key=="areas-descobertas"&&!new FilteredElementCollector(doc,view.Id).OfClass(typeof(SpatialElement)).OfType<Autodesk.Revit.DB.Architecture.Room>().Any(r=>r.Area>0))continue;
   // Empty reserve views are template references, not deliverables ready to issue.
   bool prepared=view is ViewSchedule||new FilteredElementCollector(doc,view.Id).WhereElementIsNotElementType().Any(e=>e.OwnerViewId==view.Id&&DrawingOwnership.IsAnnotation(e));
   if(!prepared)continue;
   var current=placements.FirstOrDefault(p=>p.ViewId==view.Id)?.SheetId??schedules.FirstOrDefault(s=>s.ScheduleId==view.Id)?.OwnerViewId;
   var label=entry.Key.StartsWith("planta-")&&view is ViewPlan plan?"Planta do "+(plan.GenLevel.Name.Contains("inferior",StringComparison.OrdinalIgnoreCase)||plan.GenLevel.Name.Contains("superior",StringComparison.OrdinalIgnoreCase)?"pavimento ":"")+plan.GenLevel.Name.ToLower(Implantation.Pt):entry.Label.Replace(" — preencher","");
   result.Add(new(entry.Key,label,view.Id.Value,view is ViewSchedule,current?.Value));
  }
  // Area memories of the other floors (one view per floor) go with the ground memory on the plans sheet.
  foreach(var view in MemoryAreas.FloorViews(doc))
  {
   if(!LegalCatalog.IsLegal(view)||result.Any(i=>i.ViewId==view.Id.Value))continue;
   var current=placements.FirstOrDefault(p=>p.ViewId==view.Id)?.SheetId;
   result.Add(new("memoria","Memória de áreas — "+view.GenLevel?.Name,view.Id.Value,false,current?.Value));
  }
  return result;
 }
 /// <summary>Legal views that exist but were not prepared yet, with the step that prepares them. They are left out of the distribution.</summary>
 public static List<string> Unprepared(Document doc)
 {
  var views=LegalCatalog.Views(doc);var seen=new HashSet<long>();var result=new List<string>();bool facades=false;
  foreach(var entry in LegalCatalog.ItemsFor(doc))
  {
   var view=LegalCatalog.Reference(views,entry);if(view==null||!LegalCatalog.IsLegal(view)||view is ViewSchedule||!seen.Add(view.Id.Value))continue;
   bool prepared=new FilteredElementCollector(doc,view.Id).WhereElementIsNotElementType().Any(e=>e.OwnerViewId==view.Id&&DrawingOwnership.IsAnnotation(e));
   if(prepared)continue;
   string label=entry.Label.Replace(" — preencher","");
   if(entry.Key.StartsWith("fachada-")){if(!facades)result.Add("Fachadas — rode Preparar fachadas (prepara as quatro)");facades=true;}
   else result.Add(label+" — rode Preparar legal > "+label);
  }
  return result;
 }
 public static SheetPlan Preview(Document doc,string profile,IEnumerable<long> ids,bool optimize=true,Dictionary<long,int>? scaleOverrides=null,List<PlannerMove>? moves=null)=>Run(doc,profile,ids.Distinct().ToList(),optimize,null,scaleOverrides,moves);
 internal static SheetPlan PreviewForEditor(Document doc,string profile,IEnumerable<long> selected,bool optimize)
 {
  var ids=selected.ToList();
  var site=Items(doc).FirstOrDefault(i=>i.Key=="implantacao"&&ids.Contains(i.ViewId));
  bool SiteDoesNotFit(InvalidOperationException ex)=>site!=null&&ex.Message.StartsWith(site.Label+" não cabe no carimbo",StringComparison.Ordinal);
  try{return Preview(doc,profile,ids,optimize);}
  catch(InvalidOperationException ex) when(SiteDoesNotFit(ex))
  {
   var view=(View)doc.GetElement(new ElementId(site!.ViewId));
   foreach(int scale in new[]{100,200}.Where(s=>s>view.Scale))
   {
    try
    {
     var plan=Preview(doc,profile,ids,optimize,new(){{site.ViewId,scale}});
     plan.Warnings.Add("A Implantação não cabia na escala atual. A prévia começa em 1:"+scale+"; escolha o formato e a escala antes de aplicar.");
     return plan;
    }
    catch(InvalidOperationException failure) when(SiteDoesNotFit(failure)){}
   }
   throw;
  }
 }
 public static ModuleResult Apply(Document doc,SheetPlan plan)
 {
  var result=Run(doc,plan.Profile,plan.ViewIds,plan.Optimize,plan,plan.ScaleOverrides,plan.Moves);
  var first=Sheets(doc).First(s=>s.SheetNumber==result.Pages[0].Number);
  return new(first.Id.Value,0,result.Pages.Sum(p=>p.Drawings.Count),$"{result.Pages.Count} folha(s) utilizada(s); {result.Pages.Count(p=>p.IsNew)} nova(s); {result.ReservedSheets?.Count??0} existente(s) mantida(s) como reserva. Escalas preservadas. Conteúdo manual mantido.\n"+string.Join("\n",result.Warnings));
 }
 static SheetPlan Run(Document doc,string profile,List<long> ids,bool optimize,SheetPlan? expected,Dictionary<long,int>? scaleOverrides,List<PlannerMove>? moves)
 {
  if(doc.IsFamilyDocument||doc.IsReadOnly||doc.IsWorkshared||doc.PathName.EndsWith(".rte",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Use um RVT local editável.");
  if(profile is not ("preferencial" or "r20"))throw new ArgumentException("Padrão de folhas desconhecido.");
  var items=Items(doc).Where(i=>ids.Contains(i.ViewId)).ToList();if(items.Count==0||items.Count!=ids.Count)throw new InvalidOperationException("Selecione entregáveis preparados e gere uma nova prévia.");
  if(scaleOverrides!=null&&scaleOverrides.Any(p=>!items.Any(i=>i.ViewId==p.Key&&!i.Schedule&&i.Key!="urbanistico")||p.Value is not (20 or 25 or 50 or 75 or 100 or 125 or 150 or 200 or 250 or 500 or 1000)))throw new InvalidOperationException("Escolha uma escala disponível para uma vista selecionada.");
  var sheets=Sheets(doc);var reference=sheets.FirstOrDefault(s=>Title(doc,s)!=null)??throw new InvalidOperationException("É necessária uma folha LEG com carimbo para usar como referência.");
  var zoneProfile=SheetZones.Read(doc,Title(doc,reference)!);
  var stampProfile=SheetNumberStamp.Read(doc,Title(doc,reference)!);
  var profiles=new Dictionary<long,TitleZoneProfile>();
  var stamps=new Dictionary<long,NumberStampProfile?>();
  var referenceType=Title(doc,reference)!.GetTypeId().Value;
  profiles[referenceType]=zoneProfile;
  stamps[referenceType]=stampProfile;
  var calibration=TemplateCalibration.Read(doc);
  var preferred=TemplateCalibration.ResolveTitle(doc,calibration.Title);
  var requestedTypes=(expected?.Pages.Select(p=>p.FormatSymbolId)??[]).Append(preferred?.Id.Value);
  foreach(var id in sheets.Select(s=>Title(doc,s)?.GetTypeId().Value).Concat(requestedTypes).OfType<long>().Distinct())
  {
   if(id==referenceType)continue;
   var symbol=doc.GetElement(new ElementId(id)) as FamilySymbol??throw new InvalidOperationException("O tipo de carimbo mudou desde a prévia.");
   profiles[id]=SheetZones.Read(doc,symbol);
   stamps[id]=SheetNumberStamp.Read(doc,symbol);
  }
  var types=new Dictionary<long,ElementId>();var scales=items.Where(i=>!i.Schedule).ToDictionary(i=>i.ViewId,i=>((View)doc.GetElement(new ElementId(i.ViewId))).Scale);
  var pages=new List<PlannerPage>();var warnings=new List<string>();var initialNumbers=sheets.Select(s=>s.SheetNumber).ToHashSet();
  var newSheetDependencies=new Dictionary<long,HashSet<ElementId>>();
  if(calibration.Title!=null&&preferred==null)warnings.Add("Carimbo calibrado não encontrado. Carregue a família no projeto para usar nas folhas novas.");
  if(preferred!=null&&!profiles[preferred.Id.Value].Recognized)
   warnings.Add("As faixas de notas e quadros do carimbo escolhido não foram reconhecidas. Confira a área de desenhos na prévia.");
  using var tx=new Transaction(doc,expected==null?"VEBRAM — calcular prévia (revertida)":"VEBRAM — distribuir folhas automaticamente");tx.Start();
  try
  {
   foreach(var pair in scaleOverrides??new())
   {
    var view=(View)doc.GetElement(new ElementId(pair.Key));var label=items.Single(i=>i.ViewId==pair.Key).Label;
    ApplyPreviewScale(doc,view,pair.Value,label);
    scales[pair.Key]=pair.Value;
    warnings.Add(label+" em 1:"+pair.Value+" conforme escolha nesta prévia.");
   }
   if(UrbanisticReference.RemoveUnfilledPlacement(doc)>0)warnings.Add("Colocação da referência urbanística vazia retirada da folha; vista original preservada.");
   if(!zoneProfile.Recognized)warnings.Add("Faixas laterais não reconhecidas neste carimbo; quadros mantidos na área principal.");
   // Remove only placements of the selected deliverables, never the views themselves.
   foreach(var item in items)
   {
    foreach(var vp in new FilteredElementCollector(doc).OfClass(typeof(Viewport)).Cast<Viewport>().Where(v=>v.ViewId.Value==item.ViewId).ToList())
    {
     if(doc.GetElement(vp.SheetId) is not ViewSheet sh||!LegalSheets.IsLegalSheet(sh))throw new InvalidOperationException(item.Label+": está em folha fora do conjunto LEG.");
     if(vp.Pinned)throw new InvalidOperationException(item.Label+": desfixe a vista antes de organizar.");types[item.ViewId]=vp.GetTypeId();DeletePlacement(doc,vp);
    }
    foreach(var si in new FilteredElementCollector(doc).OfClass(typeof(ScheduleSheetInstance)).Cast<ScheduleSheetInstance>().Where(s=>s.ScheduleId.Value==item.ViewId).ToList())
    {if(doc.GetElement(si.OwnerViewId) is not ViewSheet sh||!LegalSheets.IsLegalSheet(sh))continue;if(si.Pinned)throw new InvalidOperationException(item.Label+": tabela fixada.");if(((ViewSchedule)doc.GetElement(si.ScheduleId)).IsSplit())throw new InvalidOperationException(item.Label+": reúna os segmentos da tabela antes de organizar.");DeletePlacement(doc,si);}
   }
   doc.Regenerate();
   if(expected?.ManualLayout==true)
   {
    PlaceManualPages(doc,expected,sheets,reference,items,types,profiles,pages,calibration,preferred);
    var spare=new List<string>();
    Renumber(doc,pages,sheets,spare,warnings,stampProfile,stamps);
    RefreshBounds(doc,pages);
    if(scales.Any(p=>((View)doc.GetElement(new ElementId(p.Key))).Scale!=p.Value))throw new InvalidOperationException("O Revit não manteve as escalas solicitadas.");
    if(tx.Commit()!=TransactionStatus.Committed)throw new InvalidOperationException("Distribuição revertida pelo Revit.");
    return expected with{Pages=pages,Warnings=warnings,ReservedSheets=spare};
   }
   // Real native bounds include annotation and viewport titles, measured in a temporary sheet.
   // Keep the reference sheet as the measuring context. The preferred family is
   // used when new issued sheets are needed, without replacing existing stamps.
   var measuring=NewSheet(doc,reference,"VEBRAM-TEMP-"+Guid.NewGuid().ToString("N"),calibration,null);var sizes=new Dictionary<long,PaperItem>();
   foreach(var item in items)
   {
    var e=Place(doc,measuring,item,types);doc.Regenerate();var r=Bounds(e,measuring);sizes[item.ViewId]=new(item.ViewId,r.Right-r.Left,r.Top-r.Bottom);DeletePlacement(doc,e);
   }
   doc.Delete(measuring.Id);doc.Regenerate();
   int extra=Math.Max(4,sheets.Select(s=>int.Parse(s.SheetNumber[4..])).DefaultIfEmpty(0).Max())+1;
   var reusable=new Queue<int>(sheets.Select(s=>int.Parse(s.SheetNumber[4..])).Where(n=>n>4).Order());
   int NextExtra()=>reusable.Count>0?reusable.Dequeue():extra++;
   foreach(var grouping in items.GroupBy(i=>SheetPacking.PreferredSheet(i.Key,profile)).OrderBy(g=>g.Key))
   {
    int group=grouping.Key;var remaining=grouping.ToList();int groupPageCount=0;
    ViewSheet GetSheet(int n){string number="LEG-"+n.ToString("00");var s=sheets.FirstOrDefault(s=>s.SheetNumber==number);if(s==null){s=NewSheet(doc,reference,number,calibration,preferred,newSheetDependencies);sheets.Add(s);}return s;}
    var target=GetSheet(group);
    while(remaining.Count>0)
    {
     HideGuides(doc,target);doc.Regenerate();
     var mapped=SheetZones.Map(doc,target,profiles[Title(doc,target)!.GetTypeId().Value]);var area=mapped.Zones.First(z=>z.Key=="desenhos").Rect;
     var obstacles=new FilteredElementCollector(doc,target.Id).WhereElementIsNotElementType().Where(e=>e.OwnerViewId==target.Id&&!e.IsHidden(target)&&!SheetNotes.IsUnedited(e)&&!SheetNumberStamp.Generated(e)&&e.Category?.Id.Value!=(long)BuiltInCategory.OST_TitleBlocks).Select(e=>LegalSheets.Rect(e,target)).Where(r=>r!=null).Select(r=>r!.Value).ToList();
     var lateral=new List<(PlannerItem Item,PaperPlacement Placement,string Zone)>();
     foreach(var table in remaining.Where(i=>i.Key is "urbanistico" or "areas" or "portas" or "janelas"))
     {
      foreach(var zone in mapped.Zones.Where(z=>z.Key is "quadros" or "legendas").OrderBy(z=>z.Key=="quadros"?0:1))
      {var candidate=SheetPacking.Pack(zone.Rect,obstacles.Concat(lateral.Select(l=>l.Placement.Rect)).ToList(),new[]{sizes[table.ViewId]},Implantation.Feet(.006));if(candidate==null)continue;lateral.Add((table,candidate[0],zone.Key));break;}
     }
     var batch=remaining.Where(i=>!lateral.Any(l=>l.Item==i)).ToList();var layout=PreferredLayout(group,area,obstacles,batch,sizes);
     if(layout==null)
     {
      // If the entire group fits on a clean sheet, retain the group and bypass a blocked base sheet.
      if(obstacles.Count>0&&SheetPacking.Pack(area,[],batch.Select(i=>sizes[i.ViewId]).ToList(),Implantation.Feet(.012))!=null){target=GetSheet(NextExtra());continue;}
      batch=[];layout=[];
      var mainRemaining=remaining.Where(i=>!lateral.Any(l=>l.Item==i)).ToList();
      var pair=mainRemaining.Where(i=>group==3?i.Key is "corte-a" or "corte-b":group==1&&profile=="preferencial"&&i.Key is "implantacao" or "situacao").ToList();
      if(pair.Count==2){var together=SheetPacking.Pack(area,obstacles,pair.Select(i=>sizes[i.ViewId]).ToList(),Implantation.Feet(.012));if(together!=null){batch=pair;layout=together;}else if(obstacles.Count>0&&SheetPacking.Pack(area,[],pair.Select(i=>sizes[i.ViewId]).ToList(),Implantation.Feet(.012))!=null){target=GetSheet(NextExtra());continue;}}
      foreach(var item in mainRemaining.Where(i=>!batch.Contains(i)).OrderByDescending(i=>sizes[i.ViewId].Width*sizes[i.ViewId].Height))
      {var trial=SheetPacking.Pack(area,obstacles,batch.Append(item).Select(i=>sizes[i.ViewId]).ToList(),Implantation.Feet(.012));if(trial!=null){batch.Add(item);layout=trial;}}
      if(batch.Count==0&&lateral.Count==0)
      {
       if(obstacles.Count>0){target=GetSheet(NextExtra());continue;}
       var big=remaining[0];throw new InvalidOperationException($"{big.Label} não cabe no carimbo, incluindo o título, em 1:{((View)doc.GetElement(new ElementId(big.ViewId))).Scale}. "+(big.Key=="implantacao"?"Escolha Implantação 1:200 no organizador e calcule nova prévia, ou use formato maior.":"Escolha um formato maior ou revise a vista; a escala não será reduzida."));
      }
     }
     batch.AddRange(lateral.Select(l=>l.Item));layout!.AddRange(lateral.Select(l=>l.Placement));
     var page=new PlannerPage(target.SheetNumber,SheetPacking.SheetName(group,profile)+(groupPageCount>0?" — continuação":""),!initialNumbers.Contains(target.SheetNumber),area,[],obstacles,mapped.Paper,mapped.Zones,[],FormatSymbolId:Title(doc,target)?.GetTypeId().Value);
     int detail=1;
     foreach(var item in batch)
     {
      var e=Place(doc,target,item,types);if(e is Viewport vp){detail=AssignDetailNumber(doc,vp,detail);if(item.Key!="urbanistico")LegalSheetComposition.CenterLabel(doc,vp);}
      doc.Regenerate();var actual=Bounds(e,target);var dest=layout!.First(p=>p.Id==item.ViewId).Rect;ElementTransformUtils.MoveElement(doc,e.Id,new XYZ(dest.Left-actual.Left,dest.Top-actual.Top,0));doc.Regenerate();actual=Bounds(e,target);
      string zoneKey=lateral.FirstOrDefault(l=>l.Item==item).Zone??"desenhos";var destination=mapped.Zones.First(z=>z.Key==zoneKey).Rect;
      if(!destination.Contains(actual,1e-6)||obstacles.Concat(page.Drawings.Select(d=>d.Rect)).Any(o=>actual.Intersects(o,Implantation.Feet(.006))))throw new InvalidOperationException("A posição real divergiu do cálculo em "+target.SheetNumber+". Nada foi aplicado.");
      DrawingOwnership.MarkAnnotation(e);page.Drawings.Add(new(item.ViewId,item.Label,item.Schedule||item.Key=="urbanistico"?0:scales[item.ViewId],actual,zoneKey));remaining.Remove(item);
      if(item.Key is "urbanistico" or "areas"&&zoneKey=="desenhos")warnings.Add(target.SheetNumber+": "+item.Label+" não coube nas faixas laterais e foi mantido na área principal.");
     }
     // Never rename sheets that also contain unrelated manual material.
     if(obstacles.Count==0)target.Name=page.Name;SheetNotes.ClearUnedited(doc,target.Id);SheetNotes.Draw(doc,target,page,warnings);pages.Add(page);groupPageCount++;
     if(remaining.Count>0)target=GetSheet(NextExtra());
    }
    if(groupPageCount>1)warnings.Add(SheetPacking.SheetName(group,profile)+": grupo dividido em "+groupPageCount+" folhas por falta de espaço, mantendo as escalas.");
   }
   var reserved=optimize?Consolidate(doc,pages,items,sizes,types,sheets,initialNumbers,newSheetDependencies,warnings):new List<string>();
   if(moves?.Count>0)ApplyPreviewMoves(doc,pages,sheets,items,types,moves);
   Renumber(doc,pages,sheets,reserved,warnings,stampProfile,stamps);
   RefreshBounds(doc,pages);
   if(scales.Any(p=>((View)doc.GetElement(new ElementId(p.Key))).Scale!=p.Value))throw new InvalidOperationException("Escala alterada; operação revertida.");
   var result=new SheetPlan(profile,ids,pages,warnings,optimize,reserved,scaleOverrides==null?null:new Dictionary<long,int>(scaleOverrides),moves?.ToList());
   if(expected==null){tx.RollBack();return result;}
   if(!Equivalent(expected,result))throw new InvalidOperationException("O projeto mudou desde a prévia. Gere uma nova prévia antes de aplicar.");
   if(tx.Commit()!=TransactionStatus.Committed)throw new InvalidOperationException("Distribuição revertida pelo Revit.");return result;
  }
  catch(InvalidOperationException ex) when(expected==null&&optimize&&preferred!=null&&
    ex.Message.StartsWith("Sobreposição detectada ao conferir ",StringComparison.Ordinal))
  {
   if(tx.GetStatus()==TransactionStatus.Started)tx.RollBack();
   // Mixed title-block families can measure differently after consolidation.
   // Recompute independently and keep every native bounds check. The returned
   // plan records Optimize=false, so Apply reproduces exactly this fallback.
   var fallback=Run(doc,profile,ids,false,null,scaleOverrides,moves);
   fallback.Warnings.Add("A combinação automática não manteve a folga entre as vistas com o carimbo calibrado. A prévia mantém as folhas separadas, com escalas preservadas. Confira a distribuição antes de aplicar.");
   return fallback;
  }
  catch{if(tx.GetStatus()==TransactionStatus.Started)tx.RollBack();throw;}
 }
 static void ApplyPreviewScale(Document doc,View view,int scale,string label)
 {
  if(view.Scale==scale)return;
  if(doc.GetElement(view.ViewTemplateId) is View preset&&preset.Name=="ARQ VT - IMPLANTACAO - VEBRAM")
  {
   var free=preset.GetNonControlledTemplateParameterIds().ToHashSet();
   bool changed=false;
   foreach(var id in preset.GetTemplateParameterIds().Where(Implantation.IsScaleTemplateParameter))changed|=free.Add(id);
   if(changed)
   {
    preset.SetNonControlledTemplateParameterIds(free.ToList());
    doc.Regenerate();
   }
  }
  // View.Scale is the writable API; the raw scale parameter can be reported as read-only.
  try{view.Scale=scale;}
  catch(Autodesk.Revit.Exceptions.InvalidOperationException ex)
  {
   throw new InvalidOperationException(label+": o Revit recusou a escala. Confira se o modelo de vista controla a escala.",ex);
  }
  doc.Regenerate();
  if(view.Scale!=scale)throw new InvalidOperationException(label+": desmarque a opção de incluir a escala no modelo de vista e tente aplicar novamente.");
 }
 static List<PaperPlacement>? PreferredLayout(int group,LegalPaperRect area,List<LegalPaperRect> obstacles,List<PlannerItem> items,Dictionary<long,PaperItem> sizes)
 {
  double gap=Implantation.Feet(.012);
  if(obstacles.Count==0)
  {
   var rows=new List<IReadOnlyList<PaperItem>>();
   if(group==3)
   {
    var plans=items.Where(i=>i.Key is "implantacao" or "cobertura").Select(i=>sizes[i.ViewId]).ToList();var cuts=items.Where(i=>i.Key is "corte-a" or "corte-b").OrderBy(i=>i.Key).Select(i=>sizes[i.ViewId]).ToList();rows.Add(plans);rows.Add(cuts);
    var aligned=SheetPacking.Rows(area,rows,gap);if(aligned!=null)return aligned;
    rows=new(){plans};rows.AddRange(cuts.Select(c=>(IReadOnlyList<PaperItem>)new[]{c}));aligned=SheetPacking.Rows(area,rows,gap);if(aligned!=null)return aligned;
   }
   if(group==4)
   {
    var ordered=new[]{"fachada-norte","fachada-sul","fachada-leste","fachada-oeste"}.SelectMany(k=>items.Where(i=>i.Key==k)).Select(i=>sizes[i.ViewId]).ToList();rows=ordered.Chunk(2).Select(r=>(IReadOnlyList<PaperItem>)r).ToList();var aligned=SheetPacking.Rows(area,rows,gap);if(aligned!=null)return aligned;
   }
  }
  return SheetPacking.Pack(area,obstacles,items.Select(i=>sizes[i.ViewId]).ToList(),gap);
 }
 static bool Equivalent(SheetPlan a,SheetPlan b)=>a.Pages.Count==b.Pages.Count&&a.Pages.Zip(b.Pages).All(p=>p.First.Number==p.Second.Number&&p.First.Drawings.Count==p.Second.Drawings.Count&&p.First.Drawings.Zip(p.Second.Drawings).All(d=>d.First.ViewId==d.Second.ViewId&&d.First.Scale==d.Second.Scale&&Math.Abs(d.First.Rect.Left-d.Second.Rect.Left)<1e-6&&Math.Abs(d.First.Rect.Top-d.Second.Rect.Top)<1e-6&&Math.Abs(d.First.Rect.Right-d.Second.Rect.Right)<1e-6&&Math.Abs(d.First.Rect.Bottom-d.Second.Rect.Bottom)<1e-6));
 internal static FamilyInstance? TitleOf(Document doc,ViewSheet sheet)=>Title(doc,sheet);
 static FamilyInstance? Title(Document doc,ViewSheet sheet)=>new FilteredElementCollector(doc,sheet.Id).OfCategory(BuiltInCategory.OST_TitleBlocks).WhereElementIsNotElementType().OfType<FamilyInstance>().FirstOrDefault();
 static ViewSheet NewSheet(Document doc,ViewSheet reference,string number,TemplateProfile calibration,FamilySymbol? preferred,Dictionary<long,HashSet<ElementId>>? dependencies=null)
 {
  var title=Title(doc,reference)!;var sheet=ViewSheet.Create(doc,preferred?.Id??title.GetTypeId());sheet.SheetNumber=number;sheet.Name="Projeto legal — complementos";
  foreach(var id in new[]{LegalCatalog.StageId,LegalCatalog.FunctionId,LegalCatalog.StatusId})if(sheet.get_Parameter(id) is {IsReadOnly:false} p)p.Set(LegalCatalog.Text(reference,id));
  foreach(var field in StampData.Fields.Where(f=>!StampData.IsProjectField(calibration,f)))
  {
   var value=Sheets(doc).Select(s=>StampData.MappedParameter(doc,s,calibration,field)?.AsString()).FirstOrDefault(v=>!string.IsNullOrWhiteSpace(v)&&v!="Projetista"&&v!="A PREENCHER");
   if(value!=null&&StampData.MappedParameter(doc,sheet,calibration,field) is {IsReadOnly:false} target)target.Set(value);
  }
  CopySheetCount(reference,sheet);var newTitle=new FilteredElementCollector(doc,sheet.Id).OfCategory(BuiltInCategory.OST_TitleBlocks).WhereElementIsNotElementType().FirstOrDefault();if(newTitle!=null)CopySheetCount(title,newTitle);doc.Regenerate();
  // Revit creates internal sheet elements (including a sketch plane) that a
  // view-scoped collector does not return. Record only this new sheet's initial
  // dependents, so later cleanup still refuses unrelated existing dependencies.
  if(dependencies!=null)dependencies[sheet.Id.Value]=sheet.GetDependentElements(null).Append(sheet.Id).ToHashSet();
  return sheet;
 }
 // Title blocks that print "number/total" read the total from a sheet or title block text parameter.
 // New sheets start with it empty and the stamp shows "LEG-04/"; copy it from the reference sheet.
 static void CopySheetCount(Element from,Element to)
 {
  foreach(Parameter source in from.Parameters)
  {
   if(source.StorageType is not (StorageType.String or StorageType.Integer)||!source.HasValue)continue;
   string name=source.Definition?.Name??"";string lower=name.ToLowerInvariant();
   if(!(lower.Contains("total")||lower.Contains("folhas")||lower.Contains("n° de folhas")||lower.Contains("nº de folhas")))continue;
   var target=to.LookupParameter(name);if(target==null||target.IsReadOnly||target.StorageType!=source.StorageType)continue;
   if(target.StorageType==StorageType.String){if(string.IsNullOrWhiteSpace(target.AsString()))target.Set(source.AsString());}
   else if(target.AsInteger()==0)target.Set(source.AsInteger());
  }
 }
 static Element Place(Document doc,ViewSheet sheet,PlannerItem item,Dictionary<long,ElementId> types)
 {
  if(item.Schedule)return ScheduleSheetInstance.Create(doc,sheet.Id,new ElementId(item.ViewId),XYZ.Zero);
  var vp=Viewport.Create(doc,sheet.Id,new ElementId(item.ViewId),XYZ.Zero);if(types.TryGetValue(item.ViewId,out var type))vp.ChangeTypeId(type);
  if(item.Key!="urbanistico"&&doc.GetElement(new ElementId(item.ViewId)) is View placedView&&placedView.get_Parameter(BuiltInParameter.VIEW_DESCRIPTION) is {IsReadOnly:false} caption)
   caption.Set(item.Label.Replace(" — "," · "));
  if(item.Key=="urbanistico")
  {const string name="VEBRAM — quadro sem título duplicado";var source=(ElementType)doc.GetElement(vp.GetTypeId());var style=new FilteredElementCollector(doc).OfClass(typeof(ElementType)).Cast<ElementType>().FirstOrDefault(t=>t.Name==name&&t.get_Parameter(BuiltInParameter.VIEWPORT_ATTR_SHOW_LABEL)!=null)??source.Duplicate(name);style.get_Parameter(BuiltInParameter.VIEWPORT_ATTR_SHOW_LABEL).Set(0);vp.ChangeTypeId(style.Id);}
  AssignDetailNumber(doc,vp,99);doc.Regenerate();if(item.Key!="urbanistico"){LegalSheetComposition.CenterLabel(doc,vp);KeepTitleOnOneLine(doc,vp,item);}return vp;
 }
 /// <summary>
 /// The viewport title family wraps long titles onto a second line that collides with the scale.
 /// Measure the native label; if "pavimento" makes it wrap, use the usual abbreviation "pav." (scale untouched).
 /// </summary>
 static void KeepTitleOnOneLine(Document doc,Viewport vp,PlannerItem item)
 {
  if(!item.Label.Contains(" pavimento ",StringComparison.Ordinal)||doc.GetElement(new ElementId(item.ViewId)) is not View view||view.get_Parameter(BuiltInParameter.VIEW_DESCRIPTION) is not {IsReadOnly:false} caption)return;
  string full=caption.AsString();double Height(){doc.Regenerate();var o=vp.GetLabelOutline();return o.MaximumPoint.Y-o.MinimumPoint.Y;}
  caption.Set("Planta");double single=Height();caption.Set(full);double actual=Height();
  if(actual>single+Implantation.Feet(.002)){caption.Set(full.Replace(" pavimento "," pav. "));doc.Regenerate();LegalSheetComposition.CenterLabel(doc,vp);}
 }
 static int AssignDetailNumber(Document doc,Viewport viewport,int first)
 {
  // View-scoped collectors omit hidden viewports, but their detail numbers remain reserved.
  var used=new FilteredElementCollector(doc).OfClass(typeof(Viewport)).Cast<Viewport>().Where(v=>v.SheetId==viewport.SheetId&&v.Id!=viewport.Id).Select(v=>v.get_Parameter(BuiltInParameter.VIEWPORT_DETAIL_NUMBER)?.AsString()).ToHashSet();
  int number=first;while(used.Contains(number.ToString()))number++;
  viewport.get_Parameter(BuiltInParameter.VIEWPORT_DETAIL_NUMBER)?.Set(number.ToString());return number+1;
 }
 static LegalPaperRect Bounds(Element e,ViewSheet sheet)
 {var r=LegalSheets.Rect(e,sheet)??throw new InvalidOperationException("Não foi possível medir vista/título.");double p=Implantation.Feet(.002);return new(r.Left-p,r.Bottom-p,r.Right+p,r.Top+p);}
 static void DeletePlacement(Document doc,Element e)
 {var id=e.Id;if(doc.Delete(id).Any(d=>d!=id))throw new InvalidOperationException("Dependências impedem mover a vista com segurança.");}
 static void HideGuides(Document doc,ViewSheet sheet)
 {
  var ids=new FilteredElementCollector(doc,sheet.Id).WhereElementIsNotElementType().Where(e=>e.OwnerViewId==sheet.Id&&!e.IsHidden(sheet)&&e.CanBeHidden(sheet)&&(e is CurveElement c&&c.LineStyle?.Name=="ARQ Guias de composição"||e is TextNote n&&(doc.GetElement(n.GetTypeId()).Name=="ARQ Guia de composição 3.0"||n.Text.StartsWith("BASE DE PROJETO LEGAL")||n.Text.StartsWith("00 | Folha-base - preencher")||n.Text.StartsWith("Quadros complementares: inserir")||n.Text.StartsWith("PAR-01 cerâmico 9 cm;")))).Select(e=>e.Id).ToList();if(ids.Count>0)sheet.HideElements(ids);
 }
}
