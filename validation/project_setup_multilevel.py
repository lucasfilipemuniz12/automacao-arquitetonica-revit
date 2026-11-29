"""CPython/pyRevit, dry run first. Metadata-only fixture on TESTE_GENERICO_0530.
The third level uses the EXISTING storey spacing. No building is modeled.
"""
from System import AppDomain
from System.Collections.Generic import List
from System.Reflection import BindingFlags
from System import Array, Object
from pyrevit.api import DB
from pyrevit.revit.db.query import get_all_views
import clr, json
assert doc.Title == 'TESTE_GENERICO_0530'
for assembly in AppDomain.CurrentDomain.GetAssemblies():
    if assembly.GetName().Name == 'Vebram.Revit':
        asm = assembly
        clr.AddReference(assembly.Location)
from Vebram.Revit import ProjectSetup, ProjectSetupRequest, SetupSource, LegalCatalog, LegalModules, SheetPlanner
checks = []
def check(value, text):
    assert value, text
    checks.append(text)
levels = sorted(list(DB.FilteredElementCollector(doc).OfClass(DB.Level)), key=lambda l: l.Elevation)
spacing = levels[-1].Elevation - levels[-2].Elevation
check(spacing > 0, 'Fixture spacing comes from existing levels')
source = None
for view in get_all_views(doc=doc, view_types=[DB.ViewType.FloorPlan]):
    if view.GenLevel.Id == levels[-1].Id and not LegalCatalog.IsLegal(view):
        source = view
        break
tx = DB.Transaction(doc, 'TEST - third level metadata fixture')
tx.Start()
level = DB.Level.Create(doc, levels[-1].Elevation + spacing)
level.Name = 'TESTE - terceiro pavimento'
plan = DB.ViewPlan.Create(doc, source.GetTypeId(), level.Id)
plan.Name = 'CLIENTE - pavimento adicional'
tx.Commit()
check('planta-3' in list(ProjectSetup.SourceKeys(doc)), 'Wizard exposes additional floor slot')
inputs_list = List[SetupSource]()
inputs_list.Add(SetupSource('planta-3', plan.UniqueId))
request = ProjectSetupRequest(inputs_list, True, False, False, None, False, None, None)
before = DB.FilteredElementCollector(doc).OfClass(DB.View).GetElementCount()
ProjectSetup.Preview(doc, request)
check(DB.FilteredElementCollector(doc).OfClass(DB.View).GetElementCount() == before, 'Preview creates no view')
ProjectSetup.Apply(doc, request)
item = LegalCatalog.Item('planta-3')
reference = LegalCatalog.Reference(LegalCatalog.Views(doc), item)
check(reference is not None and reference.GenLevel.Id == level.Id, 'Additional plan resolves on its real level')
check(level.Name in reference.Name, 'New plan name follows actual level')
check(any(i.Key == 'planta-3' for i in LegalCatalog.ItemsFor(doc)), 'Additional plan appears in dynamic catalogue')
method = asm.GetType('Vebram.Revit.LegalModules').GetMethod('PlanReference', BindingFlags.Static | BindingFlags.NonPublic)
resolved = method.Invoke(None, Array[Object]([doc, level.Id]))
check(resolved.Id == reference.Id, 'Plant generator resolves third floor reference')
count = DB.FilteredElementCollector(doc).OfClass(DB.View).GetElementCount()
ProjectSetup.Apply(doc, request)
check(DB.FilteredElementCollector(doc).OfClass(DB.View).GetElementCount() == count, 'Repeated setup creates no duplicate')
tx = DB.Transaction(doc, 'TEST - renamed generated output')
tx.Start()
reference.Name = 'Entregavel renomeado pelo cliente'
tx.Commit()
check(LegalCatalog.Reference(LegalCatalog.Views(doc), item).Id == reference.Id, 'Renamed output resolves by ownership, not name')
check(any('referência 3' in text for text in SheetPlanner.Unprepared(doc)), 'Unprepared third plan is reported rather than silently omitted')
duplicate = List[SetupSource]()
duplicate.Add(SetupSource('planta-3', source.UniqueId))
rejected = False
try:
    ProjectSetup.Preview(doc, ProjectSetupRequest(duplicate, True, False, False, None, False, None, None))
except Exception:
    rejected = True
check(rejected, 'Existing floor reference cannot be remapped silently')
check(plan.Name == 'CLIENTE - pavimento adicional', 'Modeling source name preserved')
check(DB.FilteredElementCollector(doc).OfClass(DB.Floor).GetElementCount() == 0, 'No building floor invented to pass test')
check(len(list(doc.GetWarnings())) == 0, 'No Revit warnings introduced')
result = {'passed': len(checks), 'checks': checks, 'fixture': 'third-level metadata only, no building geometry',
          'source': plan.Name, 'reference': reference.Name, 'level': level.Name}
