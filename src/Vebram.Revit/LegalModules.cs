using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.DB.ExtensibleStorage;
namespace Vebram.Revit;
public sealed record ModuleSelection(string Key,long SourceId,long FloorId=0,bool ReplaceEdited=false,int? Scale=null);
public sealed record ModuleResult(long ViewId,int Dimensions,int Annotations,string Report);
record ModuleStamp(string Source,List<ElementStamp> Elements);
public static class LegalModules
{
 static readonly Guid SchemaId=new("20b3b538-6c86-4ef5-b245-56849fbf0480");
 internal static IReadOnlyList<ModuleResult> ApplyBatch(Document doc,IReadOnlyList<ModuleSelection> requests)
 {
  if(requests.Count==1)return [Apply(doc,requests[0])];
  if(requests.Count==0)throw new InvalidOperationException("Escolha pelo menos um pavimento.");
  using var group=new TransactionGroup(doc,"VEBRAM — preparar pavimentos");
  group.Start();
  var results=new List<ModuleResult>();
  foreach(var request in requests)
  {
   try{results.Add(Apply(doc,request));}
   catch(InvalidOperationException ex)
   {
    var source=doc.GetElement(new ElementId(request.SourceId)) as ViewPlan;
    throw new InvalidOperationException((source?.GenLevel?.Name??"Pavimento")+": "+ex.Message,ex);
   }
  }
  if(group.Assimilate()!=TransactionStatus.Committed)throw new InvalidOperationException("O Revit reverteu a geração dos pavimentos.");
  return results;
 }
 internal static ViewPlan? PlanReference(Document doc,ElementId levelId)
 {
  var views=LegalCatalog.Views(doc);
  var matches=LegalCatalog.ItemsFor(doc).Where(i=>LegalCatalog.IsPlanKey(i.Key))
   .Select(i=>LegalCatalog.Reference(views,i)).OfType<ViewPlan>().Where(p=>p.GenLevel.Id==levelId).ToList();
  if(matches.Count>1)throw new InvalidOperationException("Há mais de uma referência de planta para este pavimento. Confira as referências antes de gerar.");
  return matches.SingleOrDefault();
 }
 internal static string? PreviousPlanSource(ViewPlan? reference)=>reference==null?null:Read(reference)?.Source;
 public static ModuleResult Apply(Document doc,ModuleSelection request)
 {
  if(doc.IsFamilyDocument||doc.IsReadOnly||doc.IsWorkshared||doc.PathName.EndsWith(".rte",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Use um RVT local editável.");
  var source=doc.GetElement(new ElementId(request.SourceId)) as ViewPlan??throw new InvalidOperationException("Escolha a planta de modelagem.");
  if(source.IsTemplate||source.ViewType!=ViewType.FloorPlan)throw new InvalidOperationException("Fonte de planta inválida.");
  if(request.Key=="memoria")return MemoryAreas.Apply(doc,source,request.ReplaceEdited,request.Scale);
  if(request.Key=="esquadrias")return OpeningSchedules.Apply(doc,source); if(request.Key=="areas")
  {
   var schedule=LegalCatalog.Reference(LegalCatalog.Views(doc),LegalCatalog.Items.First(i=>i.Key=="areas")) as ViewSchedule??throw new InvalidOperationException("Q04 do V02 não encontrado. Use o template compatível.");
   var rooms=new FilteredElementCollector(doc).OfClass(typeof(SpatialElement)).OfType<Room>().ToList();
   var totals=AreaScheduleTotals.Apply(doc,schedule);
   return new(schedule.Id.Value,0,0,$"Q04 nativo do template: {rooms.Count(r=>r.Area>0)} ambientes com área; {rooms.Count(r=>r.Area<=0)} sem área.\n"+totals+"\n"+$"O quadro acompanha o modelo. Confira os ambientes e as pendências de modelagem antes de emitir.");
  }
  if(request.Key is not ("planta" or "cobertura"))throw new InvalidOperationException("Módulo ainda não habilitado.");
  var floor=doc.GetElement(new ElementId(request.FloorId)) as Floor??throw new InvalidOperationException("Escolha o piso base.");
  if(!Implantation.Footprints(doc,source).Any(f=>f.Id==floor.Id))throw new InvalidOperationException("O piso deve pertencer ao nível escolhido.");
  var contour=Implantation.GetContour(doc,floor);var bounds=floor.get_BoundingBox(null)!;
  var roofs=new FilteredElementCollector(doc).OfClass(typeof(RoofBase)).Cast<Element>().Where(e=>e.get_BoundingBox(null) is { } b&&b.Max.X>=bounds.Min.X&&b.Min.X<=bounds.Max.X&&b.Max.Y>=bounds.Min.Y&&b.Min.Y<=bounds.Max.Y).ToList();
  var waters=RoofWaters.Read(doc,roofs);if(request.Key=="cobertura"&&waters.Count==0)throw new InvalidOperationException("Não há águas de cobertura modeladas sobre esse piso.");
  var item=request.Key=="cobertura"?LegalCatalog.Items.First(i=>i.Key=="cobertura"):
   LegalCatalog.ItemsFor(doc).Where(i=>LegalCatalog.IsPlanKey(i.Key)).FirstOrDefault(i=>LegalCatalog.Reference(LegalCatalog.Views(doc),i) is ViewPlan p&&p.GenLevel.Id==source.GenLevel.Id);
  if(item==null)throw new InvalidOperationException("Não há referência de planta legal do V02 para esse nível.");
  var target=LegalCatalog.Reference(LegalCatalog.Views(doc),item) as ViewPlan;
  if(target==null)throw new InvalidOperationException("Vista legal de referência ausente. Crie o projeto a partir do V02.");
  var previous=Read(target);
  if(previous!=null&&previous.Source!=source.UniqueId)throw new InvalidOperationException("Essa vista foi preparada com outra fonte. Revise a migração antes de substituir.");
  if(previous!=null&&!request.ReplaceEdited&&previous.Elements.Any(s=>doc.GetElement(s.UniqueId) is not { } e||!DrawingOwnership.IsAnnotation(e)||DrawingOwnership.Fingerprint(e)!=s.Fingerprint))
   throw new InvalidOperationException("Marcações geradas foram editadas. Marque a opção de refazê-las após conferir suas alterações.");
  using var tx=new Transaction(doc,"VEBRAM — "+item.Label);tx.Start();
  try
  {
   if(previous!=null){var ids=previous.Elements.Select(s=>doc.GetElement(s.UniqueId)).Where(e=>e!=null&&e.OwnerViewId==target.Id&&DrawingOwnership.IsAnnotation(e)).Select(e=>e!.Id).ToList();if(ids.Count>0){var allowed=ids.ToHashSet();var removed=doc.Delete(ids);if(removed.Any(id=>!allowed.Contains(id)))throw new InvalidOperationException("Há elementos manuais dependentes das marcações geradas. A atualização foi revertida para preservá-los.");}}
   var prefs=LegalPreferenceStore.Read(doc);Preset(doc,target,source,item,request.Scale??prefs.Scale);
   var cad=new FilteredElementCollector(doc).OfClass(typeof(ImportInstance)).WhereElementIsNotElementType().Where(e=>e.CanBeHidden(target)&&!e.IsHidden(target)).Select(e=>e.Id).ToList();
   if(cad.Count>0)target.HideElements(cad);
   if(request.Key=="planta")
   {
    // Keep the legal A/B references; hide unrelated teaching/executive section symbols in this view only.
    var legalCuts=LegalCatalog.Items.Where(i=>i.Role=="CORTES").Select(i=>LegalCatalog.Reference(LegalCatalog.Views(doc),i)?.Name).Where(n=>n!=null).ToHashSet();
    doc.Regenerate();
    // The annotation is a separate OST_Viewers element, not the ViewSection itself.
    var unrelated=new FilteredElementCollector(doc,target.Id).OfCategory(BuiltInCategory.OST_Viewers).WhereElementIsNotElementType().Where(e=>e is not View&&!legalCuts.Contains(e.Name)&&e.CanBeHidden(target)&&!e.IsHidden(target)).Select(e=>e.Id).ToList();
    if(unrelated.Count>0)target.HideElements(unrelated);
   }
   var made=new List<Element>();var textType=TextType(doc);var dimensionType=LegalPreferenceStore.Dimension(doc);
   var z=target.GenLevel.Elevation;var drawing=new Drawing(doc,target,made,textType,dimensionType,z);
   double x0=contour.Min(p=>p.X),x1=contour.Max(p=>p.X),y0=contour.Min(p=>p.Y),y1=contour.Max(p=>p.Y);
   PlanAnnotationResult? planResult=null;
   if(request.Key=="planta")
   {
    // Linhas auxiliares nativas de referência; o contorno segue o piso e as paredes adjacentes.
    var c=drawing.Polygon(new[]{new XYZ(x0,y0,z),new XYZ(x1,y0,z),new XYZ(x1,y1,z),new XYZ(x0,y1,z)});
    drawing.Dimension(new[]{c[3],c[1]},new(x0,y0-Implantation.Feet(.8),z),new(x1,y0-Implantation.Feet(.8),z));
    drawing.Dimension(new[]{c[0],c[2]},new(x0-Implantation.Feet(.8),y0,z),new(x0-Implantation.Feet(.8),y1,z));
    planResult=PlanAnnotations.Apply(doc,target,source,made,textType,dimensionType,prefs);
   }
   else
   {
    var minZ=roofs.Min(r=>r.get_BoundingBox(null)!.Min.Z);var maxZ=roofs.Max(r=>r.get_BoundingBox(null)!.Max.Z);SetRange(target,minZ,maxZ);
    var drainage=Implantation.Saved(doc);
    RoofDrainage.Annotate(doc,target,waters,drainage?.SourceId==source.Id.Value?drainage:null,made);
   }
   if(!string.IsNullOrWhiteSpace(prefs.AdditionalNote))drawing.Text(new(x0,y0-Implantation.Feet(2),z),prefs.AdditionalNote);
   // The crop follows the building plus its own annotations. Annotations that land more than
   // 3 m away from the building (labels of yard/terrain rooms, stray notes) no longer stretch the
   // crop to the whole lot; they stay in the view, outside the crop, and are reported below.
   double reach=Implantation.Feet(3),bx0=x0-reach,bx1=x1+reach,by0=y0-reach,by1=y1+reach;int outside=0;
   doc.Regenerate();foreach(var annotation in made){var ab=annotation.get_BoundingBox(target);if(ab==null)continue;if(ab.Max.X<bx0||ab.Min.X>bx1||ab.Max.Y<by0||ab.Min.Y>by1){outside++;continue;}x0=Math.Max(bx0,Math.Min(x0,ab.Min.X));x1=Math.Min(bx1,Math.Max(x1,ab.Max.X));y0=Math.Max(by0,Math.Min(y0,ab.Min.Y));y1=Math.Min(by1,Math.Max(y1,ab.Max.Y));}
   var box=target.CropBox;var inverse=box.Transform.Inverse;
   // 2 m of air around building and annotations (was 3 m / 4 m): leaves room for the A/B section heads without showing the whole lot.
   var corners=new[]{inverse.OfPoint(new XYZ(x0-Implantation.Feet(2),y0-Implantation.Feet(2),z)),inverse.OfPoint(new XYZ(x1+Implantation.Feet(2),y1+Implantation.Feet(2),z))};
   box.Min=new XYZ(corners.Min(p=>p.X),corners.Min(p=>p.Y),box.Min.Z);box.Max=new XYZ(corners.Max(p=>p.X),corners.Max(p=>p.Y),box.Max.Z);target.CropBox=box;
   doc.Regenerate();foreach(var e in made)DrawingOwnership.MarkAnnotation(e);Write(target,new(source.UniqueId,made.Select(e=>new ElementStamp(e.UniqueId,DrawingOwnership.Fingerprint(e))).ToList()));
   if(tx.Commit()!=TransactionStatus.Committed)throw new InvalidOperationException("Operação revertida pelo Revit.");
   return new(target.Id.Value,made.OfType<Dimension>().Count(),made.Count,item.Label+" preparada na vista do V02.\n"+made.OfType<Dimension>().Count()+" cotas e "+made.Count+" marcações geradas.\n"+
    (planResult!=null?$"Cotas entre acabamentos: {planResult.RoomDimensions}; espessuras: {planResult.WallDimensions}; larguras de esquadrias: {planResult.OpeningDimensions}.\nRótulos com chamada externa: {planResult.ExternalLabels}.\n"+string.Join("\n",planResult.Pending):waters.Count+" águas planas reconhecidas; inclinações lidas da geometria, sem alterar o telhado.")+(outside>0?$"\n{outside} marcação(ões) a mais de 3 m da edificação ficaram fora do recorte; confira se são necessárias.":"")+"\nExecute novamente após mudanças de modelo. Revise antes de colocar na folha.");
  }
  catch{if(tx.GetStatus()==TransactionStatus.Started)tx.RollBack();throw;}
 }
 static void Preset(Document doc,ViewPlan target,ViewPlan source,Deliverable item,int scale)
 {
  var name="ARQ VT - "+item.Role+" - VEBRAM 03";var preset=new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().FirstOrDefault(v=>v.IsTemplate&&v.Name==name);
  if(preset==null){preset=target.CreateViewTemplate();preset.Name=name;}
  var excluded=preset.GetNonControlledTemplateParameterIds().ToHashSet();var controlled=preset.GetTemplateParameterIds();
  foreach(var id in controlled)if(new[]{"PLAN_VIEW_RANGE","VIEW_SCALE","VIEWER_CROP_REGION","VIEWER_CROP_REGION_VISIBLE","VIEW_PHASE"}.Contains(((BuiltInParameter)id.Value).ToString()))excluded.Add(id);
  foreach(var guid in new[]{LegalCatalog.StageId,LegalCatalog.FunctionId})if(SharedParameterElement.Lookup(doc,guid) is { } p&&controlled.Contains(p.Id))excluded.Add(p.Id);
  preset.SetNonControlledTemplateParameterIds(excluded.ToList());
  // Navigation marks clutter the drawing: elevation markers and callouts are hidden in every plan; section marks only in the roof plan
  // (on the floor plan they show where each section cuts, which the legal set needs). Applied every time, so older presets are cleaned too.
  var hiddenMarks=item.Key=="cobertura"?new[]{BuiltInCategory.OST_Elev,BuiltInCategory.OST_Callouts,BuiltInCategory.OST_Sections}:new[]{BuiltInCategory.OST_Elev,BuiltInCategory.OST_Callouts};
  foreach(var mark in hiddenMarks){var markId=new ElementId(mark);if(preset.CanCategoryBeHidden(markId))preset.SetCategoryHidden(markId,true);}
  if(LegalCatalog.IsPlanKey(item.Key))
  {
   var separators=new ElementId(BuiltInCategory.OST_RoomSeparationLines);
   if(preset.CanCategoryBeHidden(separators))
   {
    // Dimensions attached to room separators are unavailable when the category is hidden.
    preset.SetCategoryHidden(separators,false);
    var style=preset.GetCategoryOverrides(separators);
    style.SetProjectionLineColor(new Color(110,110,110));
    style.SetProjectionLineWeight(1);
    preset.SetCategoryOverrides(separators,style);
   }
  }
  target.ViewTemplateId=preset.Id;target.Scale=scale;
  var phase=target.get_Parameter(BuiltInParameter.VIEW_PHASE);if(phase is {IsReadOnly:false})phase.Set(source.get_Parameter(BuiltInParameter.VIEW_PHASE).AsElementId());
  foreach(var pair in new[]{(LegalCatalog.StageId,LegalCatalog.Stage),(LegalCatalog.FunctionId,item.Role)}){var p=target.get_Parameter(pair.Item1);if(p==null)throw new InvalidOperationException("Parâmetro ARQ ausente.");if(!LegalCatalog.Same(p.AsString(),pair.Item2)){if(p.IsReadOnly)throw new InvalidOperationException("Classificação ARQ bloqueada.");p.Set(pair.Item2);}}
 }
 static void SetRange(ViewPlan view,double min,double max)
 {using var r=view.GetViewRange();foreach(var p in new[]{PlanViewPlane.TopClipPlane,PlanViewPlane.CutPlane,PlanViewPlane.BottomClipPlane,PlanViewPlane.ViewDepthPlane})r.SetLevelId(p,view.GenLevel.Id);r.SetOffset(PlanViewPlane.TopClipPlane,max-view.GenLevel.Elevation+Implantation.Feet(1));r.SetOffset(PlanViewPlane.CutPlane,max-view.GenLevel.Elevation+Implantation.Feet(.5));r.SetOffset(PlanViewPlane.BottomClipPlane,min-view.GenLevel.Elevation-Implantation.Feet(.1));r.SetOffset(PlanViewPlane.ViewDepthPlane,min-view.GenLevel.Elevation-Implantation.Feet(.2));view.SetViewRange(r);}
 static TextNoteType TextType(Document doc)=>LegalStyles.Text(doc);
 static Schema Schema(){var s=Autodesk.Revit.DB.ExtensibleStorage.Schema.Lookup(SchemaId);if(s!=null)return s;var b=new SchemaBuilder(SchemaId);b.SetSchemaName("VebramLegalModules03");b.AddSimpleField("Json",typeof(string));return b.Finish();}
 static ModuleStamp? Read(View view){var s=Autodesk.Revit.DB.ExtensibleStorage.Schema.Lookup(SchemaId);if(s==null)return null;var e=view.GetEntity(s);return e.IsValid()?JsonSerializer.Deserialize<ModuleStamp>(e.Get<string>(s.GetField("Json"))):null;}
 static void Write(View view,ModuleStamp state){var s=Schema();var e=new Entity(s);e.Set(s.GetField("Json"),JsonSerializer.Serialize(state));view.SetEntity(e);}
 class Drawing(Document doc,View view,List<Element> made,TextNoteType textType,DimensionType dimensionType,double z)
 {
  DetailCurve Line(XYZ a,XYZ b){var c=doc.Create.NewDetailCurve(view,Autodesk.Revit.DB.Line.CreateBound(new(a.X,a.Y,z),new(b.X,b.Y,z)));made.Add(c);return c;}
  public List<DetailCurve> Polygon(IReadOnlyList<XYZ> p)=>p.Select((a,i)=>Line(a,p[(i+1)%p.Count])).ToList();
  public void Text(XYZ p,string value,bool center=false){var n=TextNote.Create(doc,view.Id,p,value,new TextNoteOptions(textType.Id){HorizontalAlignment=center?HorizontalTextAlignment.Center:HorizontalTextAlignment.Left});made.Add(n);}
  public void Dimension(IEnumerable<DetailCurve> curves,XYZ a,XYZ b){var refs=new ReferenceArray();foreach(var c in curves)refs.Append(c.GeometryCurve.Reference??new Reference(c));doc.Regenerate();made.Add(doc.Create.NewDimension(view,Autodesk.Revit.DB.Line.CreateBound(a,b),refs,dimensionType));}
  public void Arrow(XYZ center,XYZ d){var a=center-d*Implantation.Feet(.5);var b=center+d*Implantation.Feet(.5);Line(a,b);var cross=new XYZ(-d.Y,d.X,0);Line(b,b-d*Implantation.Feet(.2)+cross*Implantation.Feet(.1));Line(b,b-d*Implantation.Feet(.2)-cross*Implantation.Feet(.1));}
 }
}
