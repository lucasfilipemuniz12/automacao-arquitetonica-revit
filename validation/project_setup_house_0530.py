"""CPython/pyRevit. Only TESTE_CASA_0530, first dry run, then commit.
Exercises setup on Lucas' unchanged building, section cloning, regeneration and
native sheet distribution. A transient section fixture is always rolled back.
"""
from System import AppDomain, Array, Object, Int64, Guid
from System.Reflection import BindingFlags
from System.Collections.Generic import List
from Autodesk.Revit.DB.ExtensibleStorage import Schema
from pyrevit.api import DB
import clr, json
assert doc.Title == 'TESTE_CASA_0530'
for assembly in AppDomain.CurrentDomain.GetAssemblies():
    if assembly.GetName().Name == 'Vebram.Revit':
        asm = assembly
        clr.AddReference(assembly.Location)
from Vebram.Revit import (ProjectSetup, ProjectSetupRequest, SetupSource, LegalCatalog,
    LegalModules, ModuleSelection, Implantation, LegalSections, SectionSelection,
    MemoryAreas, SheetPlanner, Ownership, ProjectRegistrationStore)

flags = BindingFlags.Static | BindingFlags.NonPublic
def call(type_name, name, *args):
    return asm.GetType('Vebram.Revit.' + type_name).GetMethod(name, flags).Invoke(None, Array[Object](args))
def prop(value, name):
    return value.GetType().GetProperty(name).GetValue(value, None)
checks = []
outputs = []
def check(condition, message):
    assert condition, message
    checks.append(message)
def snapshot():
    data = []
    for e in list(DB.FilteredElementCollector(doc).WhereElementIsNotElementType()):
        if isinstance(e, (DB.HostObject, DB.FamilyInstance, DB.DirectShape, DB.ModelCurve)) and e.Category and e.Category.CategoryType == DB.CategoryType.Model and not e.ViewSpecific:
            box = e.get_BoundingBox(None)
            coords = None
            if box:
                coords = (box.Min.X, box.Min.Y, box.Min.Z, box.Max.X, box.Max.Y, box.Max.Z)
            data.append((e.UniqueId, e.GetTypeId().Value, coords))
    return sorted(data)
def source_state(view):
    return (view.UniqueId, view.Name, view.Scale, view.ViewTemplateId.Value)
def request(sources=None, title=None):
    return ProjectSetupRequest(sources or List[SetupSource](), True, True, True, title, False, None, None)
def previous_source(view):
    stamp = call('LegalModules', 'Read', view)
    return doc.GetElement(prop(stamp, 'Source')) if stamp else None
def base_floor(view):
    saved = Implantation.Saved(doc)
    if saved and view.Id.Value == saved.SourceId:
        return doc.GetElement(DB.ElementId(Int64(saved.FootprintId)))
    floors = Implantation.Footprints(doc, view)
    assert floors.Count > 0
    return floors[0]

before = snapshot()
warnings_before = len(list(doc.GetWarnings()))
registration_before = str(ProjectRegistrationStore.Read(doc))
views = LegalCatalog.Views(doc)
plan_sources = []
for key in ['planta-1', 'planta-2']:
    target = LegalCatalog.Reference(views, LegalCatalog.Item(key))
    source = previous_source(target)
    check(source is not None, 'Read original modeling source: ' + key)
    plan_sources.append(source)
source_states = [source_state(plan_sources[0]), source_state(plan_sources[1])]
sheet = SheetPlanner.Sheets(doc)[0]
title = next(iter(DB.FilteredElementCollector(doc, sheet.Id).OfCategory(DB.BuiltInCategory.OST_TitleBlocks).WhereElementIsNotElementType()))
setup_request = request(title=doc.GetElement(title.GetTypeId()).UniqueId)
view_count = DB.FilteredElementCollector(doc).OfClass(DB.View).GetElementCount()
ProjectSetup.Preview(doc, setup_request)
check(DB.FilteredElementCollector(doc).OfClass(DB.View).GetElementCount() == view_count, 'Setup preview preserves existing views')
ProjectSetup.Apply(doc, setup_request)
check(DB.FilteredElementCollector(doc).OfClass(DB.View).GetElementCount() == view_count, 'Existing house setup creates no duplicate references')

cut_item = LegalCatalog.Item('corte-a')
original_cut = LegalCatalog.Reference(LegalCatalog.Views(doc), cut_item)
original_name = original_cut.Name
section_schema = Schema.Lookup(Guid('4aabf71b-8772-4aa9-aa02-92f3d8c05b75'))
group = DB.TransactionGroup(doc, 'TEST - independent client section fixture')
group.Start()
try:
    tx = DB.Transaction(doc, 'TEST - preserve existing output and create section source')
    tx.Start()
    client_cut = doc.GetElement(original_cut.Duplicate(DB.ViewDuplicateOption.Duplicate))
    client_cut.Name = 'TESTE - corte do cliente'
    if section_schema and original_cut.GetEntity(section_schema).IsValid():
        client_cut.SetEntity(original_cut.GetEntity(section_schema))
    original_cut.Name = 'TESTE - corte anterior preservado'
    Ownership.Write(original_cut, 'test/preserved-section', '')
    Ownership.Write(client_cut, 'test/client-section', '')
    tx.Commit()
    client_state = source_state(client_cut)
    sources = List[SetupSource]()
    sources.Add(SetupSource('corte-a', client_cut.UniqueId))
    ProjectSetup.Apply(doc, request(sources=sources))
    clean = LegalCatalog.Reference(LegalCatalog.Views(doc), cut_item)
    check(clean.Id != client_cut.Id, 'Section source is duplicated, not adopted or edited')
    check(section_schema is None or not clean.GetEntity(section_schema).IsValid(), 'Inherited generator state is cleared only on the new copy')
    tx = DB.Transaction(doc, 'TEST - rename generated section')
    tx.Start()
    clean.Name = 'TESTE - entrega com nome personalizado'
    tx.Commit()
    check(LegalCatalog.Reference(LegalCatalog.Views(doc), cut_item).Id == clean.Id, 'Renamed section resolves by ownership')
    result_cut = LegalSections.Apply(doc, SectionSelection('corte-a', plan_sources[0].Id.Value, base_floor(plan_sources[0]).Id.Value, True, 50, False, 15, False))
    check(result_cut.ViewId == clean.Id.Value, 'Cloned section is prepared by the real generator')
    check(source_state(client_cut) == client_state, 'Client section name, scale and template preserved')
finally:
    group.RollBack()
check(LegalCatalog.Reference(LegalCatalog.Views(doc), cut_item).Name == original_name, 'Transient section fixture completely rolled back')

for source in plan_sources:
    generated = LegalModules.Apply(doc, ModuleSelection('planta', source.Id.Value, base_floor(source).Id.Value, False, None))
    outputs.append({'kind': 'planta', 'level': source.GenLevel.Name, 'id': generated.ViewId, 'dimensions': generated.Dimensions})
    check(generated.Dimensions > 0, 'Native dimensions regenerated: ' + source.GenLevel.Name)
    memory = MemoryAreas.Apply(doc, source, False, None)
    outputs.append({'kind': 'memoria', 'level': source.GenLevel.Name, 'id': memory.ViewId})
    check(memory.Annotations > 0, 'Memory regenerated: ' + source.GenLevel.Name)
for key, along in [('corte-a', True), ('corte-b', False)]:
    section = LegalSections.Apply(doc, SectionSelection(key, plan_sources[0].Id.Value, base_floor(plan_sources[0]).Id.Value, along, 50, False, 15, False))
    outputs.append({'kind': key, 'id': section.ViewId, 'dimensions': section.Dimensions})
    check(section.Annotations > 0, 'Section regenerated: ' + key)
areas = LegalModules.Apply(doc, ModuleSelection('areas', plan_sources[0].Id.Value))
outputs.append({'kind': 'areas', 'id': areas.ViewId})
check(areas.ViewId > 0, 'Native room area schedule remains available')
roof_target = LegalCatalog.Reference(LegalCatalog.Views(doc), LegalCatalog.Item('cobertura'))
roof_source = previous_source(roof_target)
check(roof_source is not None, 'Roof modeling source read from saved generator state')
roof = LegalModules.Apply(doc, ModuleSelection('cobertura', roof_source.Id.Value, base_floor(roof_source).Id.Value, False, None))
outputs.append({'kind': 'cobertura', 'id': roof.ViewId})
check(roof.Annotations > 0, 'Roof regenerated from its original modeling source')
check([source_state(plan_sources[0]), source_state(plan_sources[1])] == source_states, 'Original modeling views preserved after regeneration')
check(snapshot() == before, 'Building elements, types and bounds unchanged')
check(str(ProjectRegistrationStore.Read(doc)) == registration_before, 'Client registration and municipal inputs unchanged')
check(len(list(doc.GetWarnings())) == warnings_before, 'No new Revit warnings')
check(sum(1 for item in SheetPlanner.Items(doc) if item.Key == 'memoria') == len(plan_sources), 'Memories with shared generator identity remain distinct by floor')

if inputs.get('organize', False):
    ids = List[Int64]()
    for item in SheetPlanner.Items(doc):
        ids.Add(item.ViewId)
    plan = SheetPlanner.Preview(doc, 'preferencial', ids, True, None, None)
    SheetPlanner.Apply(doc, plan)
    check(True, 'Full legal sheet plan previewed and applied through native validation')
    page_count = plan.Pages.Count
else:
    page_count = len(list(SheetPlanner.Sheets(doc)))
result = {'passed': len(checks), 'checks': checks, 'outputs': outputs, 'sheets': page_count,
          'warnings_before': warnings_before, 'warnings_after': len(list(doc.GetWarnings()))}
