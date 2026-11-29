"""Run through pyRevit run_modify, first dry_run=True, then False, in a TESTE_CALIBRADOR copy.

Exercises production code inside Revit. Does not save/export or change building geometry.
Temporary field values and the temporary sheet are rolled back. The final floor memory
is regenerated with the profile selected in the UI. Requires the four-floor Lucas fixture.
"""
import json
from pyrevit.api import DB
from System import AppDomain, Array, Object, Int64
from System.Reflection import BindingFlags

assert doc.Title == 'TESTE_CALIBRADOR', 'Use only the named disposable test copy.'
asm = None
for assembly in AppDomain.CurrentDomain.GetAssemblies():
    if assembly.GetName().Name == 'Vebram.Revit':
        asm = assembly
        break
flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic

def call(type_name, method, *args):
    return asm.GetType('Vebram.Revit.' + type_name).GetMethod(method, flags).Invoke(None, Array[Object](args))

def prop(value, name):
    return value.GetType().GetProperty(name).GetValue(value, None)

def save(profile):
    tx = DB.Transaction(doc, 'TESTE - perfil')
    tx.Start()
    try:
        call('TemplateCalibration', 'Save', doc, profile)
        assert tx.Commit() == DB.TransactionStatus.Committed
    except:
        if tx.GetStatus() == DB.TransactionStatus.Started:
            tx.RollBack()
        raise

def snapshot():
    rows = []
    for floor_item in list(DB.FilteredElementCollector(doc).OfClass(DB.Floor)):
        rows.append((floor_item.Id.Value, floor_item.GetTypeId().Value, floor_item.LevelId.Value,
                     floor_item.get_Parameter(DB.BuiltInParameter.HOST_AREA_COMPUTED).AsDouble()))
    return sorted(rows)

profile = call('TemplateCalibration', 'Read', doc)
payload = call('TemplateCalibration', 'Json', profile)
original = json.loads(payload)
assert original['Floors'], 'Save a floor classification in the calibration UI first.'
before = snapshot()
warnings_before = len(list(doc.GetWarnings()))
checks = []

def check(condition, label):
    assert condition, label
    checks.append(label)

empty = {'Floors': {}, 'Title': None, 'StampFields': {}}
invalid = [
    dict(empty, Floors={'x': 'invalid-class'}),
    dict(empty, Floors={'x': None}),
    dict(empty, Title={'Family': '', 'Type': 'x'}),
    dict(empty, StampFields={'unknown': {'Owner': 'folha', 'Parameter': 'nome:x'}}),
    dict(empty, StampFields={'projetado': {'Owner': 'folha', 'Parameter': 'builtin:' + str(int(DB.BuiltInParameter.SHEET_NUMBER))}}),
    dict(empty, StampFields={'projetado': {'Owner': 'folha', 'Parameter': 'guid:d3c5bf6c-c2ad-4cba-a6b6-c743ddcf3db3'}}),
    dict(empty, StampFields={'projetado': {'Owner': 'folha', 'Parameter': 'builtin:' + str(int(DB.BuiltInParameter.SHEET_DRAWN_BY))}}),
]
for index, value in enumerate(invalid):
    refused = False
    try:
        call('TemplateCalibration', 'Parse', json.dumps(value))
    except Exception:
        refused = True
    check(refused, 'Invalid profile refused: ' + str(index + 1))
check(json.loads(call('TemplateCalibration', 'Json', call('TemplateCalibration', 'Parse', payload))) == original,
      'Profile JSON round trip')

memories = []
ground = None
upper = None
for plan_item in list(DB.FilteredElementCollector(doc).OfClass(DB.ViewPlan)):
    if not plan_item.IsTemplate and 'VEBRAM - Mem' in plan_item.Name:
        memories.append(plan_item)
        if plan_item.GenLevel.Elevation == 0:
            ground = plan_item
        if plan_item.GenLevel.Id.Value == 694:
            upper = plan_item
source_id = prop(call('MemoryAreaState', 'Read', ground), 'Source')
source = doc.GetElement(source_id)
floor = doc.GetElement(DB.ElementId(Int64(375488)))
floor_name = doc.GetElement(floor.GetTypeId()).get_Parameter(DB.BuiltInParameter.SYMBOL_NAME_PARAM).AsString()

group = DB.TransactionGroup(doc, 'TESTE - escolhas temporarias do calibrador')
group.Start()
try:
    alternate = json.loads(payload)
    alternate['Floors'][floor_name] = 'externa'
    alternate['StampFields']['projetado'] = {
        'Owner': 'folha', 'Parameter': 'builtin:' + str(int(DB.BuiltInParameter.SHEET_ISSUE_DATE))}
    candidate = call('TemplateCalibration', 'Parse', json.dumps(alternate))
    save(candidate)
    call('MemoryAreas', 'Apply', doc, source, False, None)
    color = ground.GetElementOverrides(floor.Id).SurfaceForegroundPatternColor
    check((color.Red, color.Green, color.Blue) == (190, 190, 190), 'Explicit floor class overrides its name')
    measured = False
    for note in list(DB.FilteredElementCollector(doc, ground.Id).OfClass(DB.TextNote)):
        if '60,99' in note.Text and 'externa' in note.Text:
            measured = True
    check(measured, 'Calibrated class measured: 60.99 m2')

    from System.Collections.Generic import Dictionary
    from System import String
    values = Dictionary[String, String]()
    values.Add('projetado', 'TESTE CALIBRADOR - CAMPO MAPEADO')
    call('StampData', 'Apply', doc, values)
    sheets = list(call('StampData', 'LegalSheetsOf', doc))
    fields_match = True
    for sheet_item in sheets:
        fields_match = fields_match and sheet_item.get_Parameter(DB.BuiltInParameter.SHEET_ISSUE_DATE).AsString() == values['projetado']
    check(fields_match, 'Stamp writes the mapped field on every LEG sheet')
    preferred = call('TemplateCalibration', 'ResolveTitle', doc, prop(candidate, 'Title'))
    check(preferred is not None, 'Chosen title block resolves by family and type')
    tx = DB.Transaction(doc, 'TESTE - folha temporaria')
    tx.Start()
    created = call('SheetPlanner', 'NewSheet', doc, sheets[0], 'LEG-TESTE-CALIBRADOR', candidate, preferred, None)
    title = next(iter(DB.FilteredElementCollector(doc, created.Id).OfCategory(DB.BuiltInCategory.OST_TitleBlocks)))
    check(title.GetTypeId() == preferred.Id, 'New sheet uses the calibrated title block')
    check(created.get_Parameter(DB.BuiltInParameter.SHEET_ISSUE_DATE).AsString() == values['projetado'],
          'New sheet inherits the mapped per-sheet field')
    tx.Commit()
finally:
    group.RollBack()

call('MemoryAreas', 'Apply', doc, source, False, None)
color = ground.GetElementOverrides(floor.Id).SurfaceForegroundPatternColor
check((color.Red, color.Green, color.Blue) == (230, 160, 110), 'Saved UI profile restored: internal floor')
upper_source = doc.GetElement(prop(call('MemoryAreaState', 'Read', upper), 'Source'))
call('MemoryAreas', 'Apply', doc, upper_source, False, None)
check(doc.GetElement(DB.ElementId(Int64(386433))).IsHidden(upper), 'Upper structural slab remains outside finish classes')
check(snapshot() == before, 'Floor identity, type, level and area unchanged')
check(len(list(doc.GetWarnings())) == warnings_before, 'No new Revit warnings')
result = {'passed': len(checks), 'checks': checks, 'warnings_before': warnings_before,
          'warnings_after': len(list(doc.GetWarnings())), 'profile': original,
          'assembly_version': str(asm.GetName().Version)}
