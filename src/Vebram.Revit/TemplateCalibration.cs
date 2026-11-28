using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;

namespace Vebram.Revit;

internal sealed record CalibratedTitle(string Family,string Type);
internal sealed record CalibratedField(string Owner,string Parameter);
internal sealed record TemplateProfile(
 Dictionary<string,string> Floors,CalibratedTitle? Title,Dictionary<string,CalibratedField> StampFields)
{
 internal static TemplateProfile Empty()=>new(new(),null,new());
}

internal static class TemplateCalibration
{
 static readonly Guid Id=new("5dbe0511-cbe4-4e06-a0ce-708e15ba94a9");
 static Schema? Schema(bool create)
 {
  var existing=Autodesk.Revit.DB.ExtensibleStorage.Schema.Lookup(Id);
  if(existing!=null||!create)return existing;
  var builder=new SchemaBuilder(Id);
  builder.SetSchemaName("VebramTemplateProfile");
  builder.AddSimpleField("Json",typeof(string));
  return builder.Finish();
 }
 internal static TemplateProfile Read(Document doc)
 {
  var schema=Schema(false);
  if(schema==null)return TemplateProfile.Empty();
  var storage=Storage(doc,schema);
  return storage==null?TemplateProfile.Empty():Parse(storage.GetEntity(schema).Get<string>(schema.GetField("Json")));
 }
 static DataStorage? Storage(Document doc,Schema schema)=>new FilteredElementCollector(doc)
  .OfClass(typeof(DataStorage)).Cast<DataStorage>().FirstOrDefault(s=>s.GetEntity(schema).IsValid());
 internal static void Save(Document doc,TemplateProfile profile)
 {
  profile=Parse(Json(profile));
  var schema=Schema(true)!;
  var storage=Storage(doc,schema)??DataStorage.Create(doc);
  var entity=new Entity(schema);
  entity.Set(schema.GetField("Json"),Json(profile));
  storage.SetEntity(entity);
 }
 internal static string Json(TemplateProfile profile)=>JsonSerializer.Serialize(profile,new JsonSerializerOptions{WriteIndented=true});
 internal static TemplateProfile Parse(string json)
 {
  var profile=JsonSerializer.Deserialize<TemplateProfile>(json)??throw new InvalidOperationException("Perfil de template vazio.");
  if(profile.Floors==null||profile.StampFields==null||
     profile.Floors.Any(p=>string.IsNullOrWhiteSpace(p.Key)||p.Value==null||!MemoryAreas.CalibrationClasses.ContainsKey(p.Value))||
     (profile.Title!=null&&(string.IsNullOrWhiteSpace(profile.Title.Family)||string.IsNullOrWhiteSpace(profile.Title.Type)))||
     profile.StampFields.Keys.Any(k=>!StampData.Fields.Any(f=>f.Key==k))||
     profile.StampFields.Values.Any(f=>f==null||f.Owner is not ("projeto" or "folha")||!AllowedParameterKey(f.Parameter))||
     profile.StampFields.Values.Distinct().Count()!=profile.StampFields.Count)
   throw new InvalidOperationException("Perfil inválido: confira as classes dos pisos e as associações de campos do carimbo.");
  var destinations=StampData.Fields.Select(f=>profile.StampFields.GetValueOrDefault(f.Key)??
   new CalibratedField(f.Project?"projeto":"folha","builtin:"+((long)f.Parameter).ToString(System.Globalization.CultureInfo.InvariantCulture)));
  if(destinations.Distinct().Count()!=StampData.Fields.Length)
   throw new InvalidOperationException("Selecione um parâmetro diferente para cada campo do carimbo.");
  return profile;
 }
 internal static bool AllowedParameterKey(string? key)
 {
  if(string.IsNullOrWhiteSpace(key))return false;
  if(key.StartsWith("guid:",StringComparison.Ordinal)&&Guid.TryParse(key[5..],out var guid))
   return guid!=LegalCatalog.StageId&&guid!=LegalCatalog.FunctionId&&guid!=LegalCatalog.StatusId;
  if(key.StartsWith("nome:",StringComparison.Ordinal))return !string.IsNullOrWhiteSpace(key[5..]);
  if(!key.StartsWith("builtin:",StringComparison.Ordinal)||!long.TryParse(key[8..],out var id))return false;
  if(id==(long)BuiltInParameter.SHEET_NUMBER||id==(long)BuiltInParameter.SHEET_NAME)return false;
  var name=Enum.GetName(typeof(BuiltInParameter),(BuiltInParameter)id)??"";
  return !(name.StartsWith("IFC",StringComparison.Ordinal)&&name.EndsWith("GUID",StringComparison.Ordinal));
 }
 internal static List<FamilySymbol> TitleTypes(Document doc)=>new FilteredElementCollector(doc)
  .OfCategory(BuiltInCategory.OST_TitleBlocks).OfClass(typeof(FamilySymbol)).Cast<FamilySymbol>()
  .OrderBy(t=>t.FamilyName,StringComparer.CurrentCultureIgnoreCase).ThenBy(t=>t.Name).ToList();
 internal static FamilySymbol? ResolveTitle(Document doc,CalibratedTitle? title)
 {
  if(title==null)return null;
  return TitleTypes(doc).FirstOrDefault(t=>t.FamilyName==title.Family&&t.Name==title.Type);
 }
 internal static string ParameterKey(Parameter p)
 {
  if(p.IsShared)return "guid:"+p.GUID.ToString("D");
  if(p.Id.Value<0)return "builtin:"+p.Id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
  return "nome:"+p.Definition.Name;
 }
 internal static bool WritableText(Parameter p)=>p.StorageType==StorageType.String&&!p.IsReadOnly&&AllowedParameterKey(ParameterKey(p));
 internal static Parameter? ResolveParameter(Element? holder,string key)
 {
  if(holder==null)return null;
  var matches=holder.Parameters.Cast<Parameter>().Where(WritableText).Where(p=>ParameterKey(p)==key).Take(2).ToList();
  return matches.Count==1?matches[0]:null;
 }
}
