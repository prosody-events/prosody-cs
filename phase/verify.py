import json, re, sys, statistics, os
from pathlib import Path
os.chdir(Path(__file__).parent)
rows=list(map(json.loads,open('runs.ndjson')))
errors=[]
def check(ok,detail):
 if not ok: errors.append(name+' '+detail)
def pair(r):
 try:
  a,b=r['current'],r['previous']
  return sorted((v['member'],v['write'],v['frames'][0]['name']) for v in (a,b))
 except (KeyError,IndexError):return str(r)[:300]
bus='Xunit.Internal.MessageBus.'
known=sorted([(bus+'disposed',True,bus+'Dispose'),(bus+'disposed',False,bus+'ReporterWorker')])
controls=['race','safe','dead']
sizes={'solo':1,'plain':1,'source':32,'guard':32,'live':1,'oldclass':2,'newclass':2,'throwclass':2}
workloads=sys.argv[1:] or [*controls,*sizes]
for w in workloads:
 for mode in range(3):
  group=[]
  knownruns=0
  for rep in range(3):
   name=f'{w}{rep}-{mode}'
   matches=[r for r in rows if r['name']==name]
   check(len(matches)==1,'missing or duplicate result')
   if len(matches)!=1:continue
   row=matches[0];group.append(row)
   log=Path(name+'.log').read_text(errors='replace')
   log=re.sub(r'\x1b\[[0-?]*[ -/]*[@-~]','',log)
   rc=row['exit'];records=[]
   if mode:
    try:records=list(map(json.loads,open(name+'.json')))
    except (OSError,ValueError):check(False,'missing or malformed JSON')
    if w in controls:
     if w=='safe':check(rc==0 and not records and '20000' in log,'locked control')
     if w=='race':check(rc==66 and 'WARNING: DATA RACE' in log and 'Program.cs:11' in log and any(r.get('current',{}).get('member')=='Box.Value' for r in records),'missed counter race')
     if w=='dead':check(rc==66 and 'DEADLOCK: these threads' in log and 'Program.cs:6' in log and any(r.get('stuck') for r in records),'missed deadlock')
     continue
    knownruns+=any(pair(r)==known for r in records)
    for r in records:check(pair(r)==known,'review unexpected stack pair '+str(pair(r)))
    check('0 lost)' in log and not re.search(r'\b[1-9]\d* (failed|skipped|lost)\b',log),'review instrumentation health')
    for asm in (['Solo'] if w=='solo' else ['Prosody','Plain' if w=='plain' else 'Prosody.Tests']):
     check(re.search(r'^race: '+re.escape(asm)+r': [1-9]\d* methods, .*0 skipped, 0 failed',log,re.M),'missing '+asm)
   if w in controls:
    check(rc==(124 if w=='dead' else 0),'baseline control status')
    if w=='safe':check('20000' in log,'baseline count')
    continue
   failures={'source':2,'oldclass':1,'throwclass':1}.get(w,0)
   if w=='plain':
    check('PASS sends=9' in log and 'active=0 overlap=0' in log and 'libprosody_ffi.so' in log,'plain lifecycle')
   else:
    for k,v in dict(total=sizes[w],failed=failures,skipped=0,succeeded=sizes[w]-failures).items():
     check(re.search(r'^  '+k+': '+str(v)+r'\s*$',log,re.M),'unexpected '+k)
    if w=='source':check(all('failed TrialAlreadyCancelled(timer: '+b+')' in log for b in ('True','False')),'unexpected failure identity')
    if w in ('oldclass','throwclass'):check('failed ClassifierCannotOverridePreCancellation(cancelled: True)' in log,'unexpected classifier failure')
   check(rc==(2 if failures else 66 if records else 0),'exit '+str(rc))
  if group:
   med=lambda k:round(statistics.median(r[k] for r in group),3)
   print(w,mode,len(group),'wall',med('seconds'),'processKiB',med('peakKiB'),'groupKiB',med('groupKiB') if all('groupKiB' in r for r in group) else '-', 'runner',knownruns)
for e in errors:print('REVIEW',e)
sys.exit(bool(errors))
