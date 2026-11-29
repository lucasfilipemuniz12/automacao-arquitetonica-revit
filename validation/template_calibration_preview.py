"""CPython through pyRevit, in the saved TESTE_CALIBRADOR fixture only.

run_modify(dry_run=True, inputs={"apply": True}) checks preview/apply together.
The preview deliberately chooses the stock A1 family alongside existing ARQ
families and tests the announced fallback, keeping native collision validation.
"""
from System import AppDomain, Int64
from System.Collections.Generic import List
import clr

assert doc.Title == 'TESTE_CALIBRADOR'
for assembly in AppDomain.CurrentDomain.GetAssemblies():
    if assembly.GetName().Name == 'Vebram.Revit':
        clr.AddReference(assembly.Location)
from Vebram.Revit import SheetPlanner

ids = List[Int64]()
for item in SheetPlanner.Items(doc):
    ids.Add(item.ViewId)
plan = SheetPlanner.Preview(doc, 'preferencial', ids, True, None, None)
assert not plan.Optimize, 'Mixed-family fixture should use the announced separate-sheet fallback.'
rows = []
chosen = False
for page in plan.Pages:
    rows.append({'number': page.Number, 'new': page.IsNew,
                 'title_type': page.FormatSymbolId, 'views': page.Drawings.Count})
    if page.IsNew and page.FormatSymbolId == 4428:
        chosen = True
assert chosen, 'New sheet must use the selected A1 title block.'
assert plan.Pages.Count == 5
messages = list(plan.Warnings)
assert any('separadas' in message for message in messages)
applied = False
if inputs.get('apply', False):
    SheetPlanner.Apply(doc, plan)
    applied = True
result = {'passed': 4 + int(applied), 'pages': rows, 'optimize': plan.Optimize,
          'warnings': messages, 'applied': applied}
