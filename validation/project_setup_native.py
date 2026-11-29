"""CPython/pyRevit. Use dry_run=True first, then commit in TESTE_PREPARACAO_GENERICO.
Fixture: a new project from Autodesk Default_M_ENU.rte, saved as an RVT.
Does not save/export documents or create building geometry.
"""
import json
import clr
from System import AppDomain, Guid
from System.Collections.Generic import List
from pyrevit.api import DB

assert doc.Title == 'TESTE_PREPARACAO_GENERICO'
for assembly in AppDomain.CurrentDomain.GetAssemblies():
    if assembly.GetName().Name == 'Vebram.Revit':
        clr.AddReference(assembly.Location)
from Vebram.Revit import ProjectSetup, ProjectSetupRequest, SetupSource, ParameterSetup, LegalCatalog

checks = []
def check(value, label):
    assert value, label
    checks.append(label)
def count_views():
    return DB.FilteredElementCollector(doc).OfClass(DB.View).GetElementCount()
def model_ids():
    result_ids = []
    for e in list(DB.FilteredElementCollector(doc).WhereElementIsNotElementType()):
        # Duplicated views have their own work-plane/sun-path helpers, which Revit
        # categorizes as model elements. Compare physical building elements only.
        if isinstance(e, (DB.HostObject, DB.FamilyInstance, DB.DirectShape, DB.ModelCurve)) and e.Category and e.Category.CategoryType == DB.CategoryType.Model and not e.ViewSpecific:
            result_ids.append(e.UniqueId)
    return sorted(result_ids)
def view_state(view):
    return (view.UniqueId, view.Name, view.Scale, view.ViewTemplateId.Value,
            view.CropBoxActive, view.CropBoxVisible)
def request(sources=None, title=None, dimension=None, scale=None, areas=False, urban=False, sheet=False, parameters=True):
    return ProjectSetupRequest(sources or List[SetupSource](), parameters, areas, urban, title, sheet, dimension, scale)
def refuses(value, label):
    previous = count_views()
    rejected = False
    try:
        ProjectSetup.Preview(doc, value)
    except Exception:
        rejected = True
    check(rejected and count_views() == previous, label)

before = model_ids()
warnings_before = len(list(doc.GetWarnings()))
initial = ProjectSetup.Inspect(doc)
check(initial.Schema == 'vebram.project-readiness.v1', 'Versioned readiness report')
check(not doc.IsModified, 'Inspection does not modify project')
check(all(item.State == 'configurar' for item in ParameterSetup.Check(doc)), 'Autodesk template has no VEBRAM parameter contract')

plans = []
levels = set()
for view in list(DB.FilteredElementCollector(doc).OfClass(DB.ViewPlan)):
    if view.IsTemplate or view.ViewType != DB.ViewType.FloorPlan:
        continue
    if view.GenLevel.Id.Value in levels or not view.CanViewBeDuplicated(DB.ViewDuplicateOption.Duplicate):
        continue
    plans.append(view)
    levels.add(view.GenLevel.Id.Value)
plans.sort(key=lambda v: v.GenLevel.Elevation)
check(len(plans) >= 2, 'Native template provides two model plans')
source_states = [view_state(plans[0]), view_state(plans[1])]
title = None
for symbol in list(DB.FilteredElementCollector(doc).OfCategory(DB.BuiltInCategory.OST_TitleBlocks).OfClass(DB.FamilySymbol)):
    title = symbol
    break
check(title is not None, 'A native non-ARQ title block is loaded')
check(not title.FamilyName.startswith('ARQ'), 'Selected title family is independent of ARQ')
dimension = None
for style in list(DB.FilteredElementCollector(doc).OfClass(DB.DimensionType)):
    if style.StyleType == DB.DimensionStyleType.Linear:
        dimension = style
        break
check(dimension is not None, 'Native linear dimension style available')

bad = List[SetupSource]()
bad.Add(SetupSource('unknown', plans[0].UniqueId))
refuses(request(sources=bad), 'Unknown reference refused without edits')
bad = List[SetupSource]()
bad.Add(SetupSource('planta-1', plans[0].UniqueId))
bad.Add(SetupSource('planta-1', plans[1].UniqueId))
refuses(request(sources=bad), 'Duplicate role refused')
bad = List[SetupSource]()
bad.Add(SetupSource('planta-1', plans[0].UniqueId))
bad.Add(SetupSource('planta-2', plans[0].UniqueId))
refuses(request(sources=bad), 'Same floor in both slots refused')
bad = List[SetupSource]()
bad.Add(SetupSource('corte-a', plans[0].UniqueId))
refuses(request(sources=bad), 'Plan cannot stand in for a section')
refuses(request(sheet=True), 'First sheet requires explicit title block')
refuses(request(dimension=plans[0].UniqueId), 'Non-dimension element refused as style')
refuses(request(scale=75), 'Unsupported default scale refused')

sources = List[SetupSource]()
sources.Add(SetupSource('planta-1', plans[0].UniqueId))
sources.Add(SetupSource('planta-2', plans[1].UniqueId))
sources.Add(SetupSource('cobertura', plans[1].UniqueId))
sources.Add(SetupSource('situacao', plans[0].UniqueId))
refuses(request(sources=sources, parameters=False), 'Required parameter setup cannot be skipped')
selection = request(sources=sources, title=title.UniqueId, dimension=dimension.UniqueId, scale=100, areas=True, urban=True, sheet=True)
old_count = count_views()
preview = ProjectSetup.Preview(doc, selection)
check(preview.Operations.Count > 0 and count_views() == old_count, 'Preview lists operations without creating elements')
report = ProjectSetup.Apply(doc, selection)
check(all(item.State == 'pronto' for item in ParameterSetup.Check(doc)), 'Native parameter contract installed')
all_views = LegalCatalog.Views(doc)
for key in ['planta-1', 'planta-2', 'cobertura', 'situacao', 'areas', 'urbanistico']:
    reference = None
    for item in LegalCatalog.Items:
        if item.Key == key:
            reference = LegalCatalog.Reference(all_views, item)
            break
    check(reference is not None, 'Reference available: ' + key)
    if key not in ['areas']:
        check(LegalCatalog.IsLegal(reference), 'New reference classified: ' + key)
check([view_state(plans[0]), view_state(plans[1])] == source_states, 'Original plan names, scales, templates and crops preserved')
check(model_ids() == before, 'No building geometry created or changed')
check(len(list(doc.GetWarnings())) == warnings_before, 'No new Revit warnings')

sheet = None
for candidate in list(DB.FilteredElementCollector(doc).OfClass(DB.ViewSheet)):
    if candidate.SheetNumber == 'LEG-01':
        sheet = candidate
        break
check(sheet is not None, 'First LEG sheet created')
placed_title = next(iter(DB.FilteredElementCollector(doc, sheet.Id).OfCategory(DB.BuiltInCategory.OST_TitleBlocks).WhereElementIsNotElementType()))
check(placed_title.GetTypeId() == title.Id, 'First LEG uses the chosen non-ARQ family')
decoded = json.loads(ProjectSetup.Json(report))
check(len(decoded['Candidates']) > 0, 'JSON exposes real source/type IDs for an AI client')
check(any(c['UniqueId'] == plans[0].UniqueId and 'planta-1' in c['Keys'] for c in decoded['Candidates']), 'Source candidates are identified without name guessing')
check(any(c['UniqueId'] == dimension.UniqueId and c['Kind'] == 'cota' for c in decoded['Candidates']), 'Dimension candidates and units exposed')
old_count = count_views()
ProjectSetup.Apply(doc, selection)
check(count_views() == old_count, 'Repeated setup creates no duplicate views or sheets')

group = DB.TransactionGroup(doc, 'TEST - incompatible parameter binding')
group.Start()
try:
    parameter = DB.SharedParameterElement.Lookup(doc, LegalCatalog.StageId)
    tx = DB.Transaction(doc, 'TEST - incomplete binding')
    tx.Start()
    categories = app.Create.NewCategorySet()
    categories.Insert(DB.Category.GetCategory(doc, DB.BuiltInCategory.OST_Views))
    doc.ParameterBindings.ReInsert(parameter.GetDefinition(), app.Create.NewInstanceBinding(categories), DB.GroupTypeId.IdentityData)
    tx.Commit()
    check(any(item.State == 'bloqueio' for item in ParameterSetup.Check(doc)), 'Wrong categories detected despite correct shared GUID')
    refuses(selection, 'Existing incompatible binding is not overwritten')
finally:
    group.RollBack()
check(all(item.State == 'pronto' for item in ParameterSetup.Check(doc)), 'Temporary binding test fully restored')
check(model_ids() == before, 'Geometry unchanged after all cases')
result = {'passed': len(checks), 'checks': checks, 'warnings_before': warnings_before,
          'warnings_after': len(list(doc.GetWarnings())), 'source_names': [plans[0].Name, plans[1].Name],
          'title_family': title.FamilyName, 'readiness': json.loads(ProjectSetup.Json(ProjectSetup.Inspect(doc)))}
