"""Diagnostic-only follow-up. All runs are fresh processes; scoped includes are not suppressions or CI gates."""
import os, sys, json, re, statistics, tempfile, subprocess, shutil
from pathlib import Path
import run as driver
args = ['Solo/bin/Debug/net10.0/Solo.dll','--output','Detailed']
config = [('baseline',0,[]), ('broad',1,[]), ('broad-delay',2,[]),
          ('solo-only',1,['--include','Solo']), ('solo-only-delay',2,['--include','Solo'])]
for i in range(15):
 for j in range(len(config)):
  label,mode,opts=config[(i+j)%len(config)]
  driver.run(f'repeat-{label}-{i:02}',mode,opts+args,60)
# Separate scoped Prosody test runs, only to compare runner noise.
classes=['Prosody.Tests.Unit.'+x for x in ['EventHandlerBridgeCancellationTests','DisposalTests','ProsodyClientSendTests']]
for i in range(3):
 for j in range(2):
  mode=1+(i+j)%2
  driver.run(f'scoped-source-{i}-{mode}',mode,['--include','Prosody,Prosody.Tests','../prosody-cs/test/Prosody.Tests/bin/Debug/net10.0/Prosody.Tests.dll','--output','Detailed','--filter-class',*classes],90)
rows=list(map(json.loads,open('runs.ndjson')))
for label,mode,opts in config:
 group=[r for r in rows if r['name'].startswith(f'repeat-{label}-') and re.fullmatch(r'\d{2}',r['name'].removeprefix(f'repeat-{label}-'))]
 if len(group)!=15: raise RuntimeError(f'{label} expected 15 launches, got {len(group)}')
 print(label,'exits',{rc:sum(r['exit']==rc for r in group) for rc in sorted(set(r['exit'] for r in group))},'median wall',statistics.median(r['seconds'] for r in group),'peakKiB',statistics.median(r['peakKiB'] for r in group),flush=True)
 for r in group:
  name=r['name']; log=re.sub(r'\x1b\[[0-?]*[ -/]*[@-~]','',Path(name+'.log').read_text(errors='replace'))
  # Do not silently call a crash a passing detector invocation.
  if not all(re.search(r'^  '+k+': '+str(v)+r'\s*$',log,re.M) for k,v in {'total':1,'succeeded':1,'failed':0,'skipped':0}.items()):
   print('REVIEW missing/mismatched test summary',name,flush=True)
  if mode:
   try: reports=list(map(json.loads,open(name+'.json')))
   except (OSError,ValueError):
    print('REVIEW missing/malformed JSON',name,flush=True);continue
   print(name,'reports',len(reports),'exit',r['exit'],flush=True)
# If a broad solo crash recurs, try three additional processes per broad mode with local
# crash diagnostics. No dump, crash-report JSON or memory contents are uploaded.
if any(r['name'].startswith('repeat-broad') and r['exit']==139 for r in rows):
 with tempfile.TemporaryDirectory(prefix='race-solo-dump-',dir=os.environ.get('RUNNER_TEMP','/tmp')) as tmp:
  env={'DOTNET_DbgEnableMiniDump':'1','DOTNET_DbgMiniDumpType':'1',
       'DOTNET_CreateDumpDiagnostics':'1','DOTNET_DbgMiniDumpName':tmp+'/solo-%p.dmp'}
  saved={k:os.environ.get(k) for k in env}
  os.environ.update(env)
  try:
   for i in range(3):
    for mode in (1,2):
     driver.run(f'crashdiag-{i}-{mode}',mode,args,90)
  finally:
   for k,v in saved.items():
    if v is None:os.environ.pop(k,None)
    else:os.environ[k]=v
  # Stack-only diagnostic, if gdb and ELF cores are available. Exclude arguments/memory.
  if shutil.which('gdb'):
   with open('native-crash-stacks.log','w') as out:
    for p in Path(tmp).glob('*.dmp'):
     print(f'Native stack for {p.name}',file=out,flush=True)
     try:
      subprocess.run(['gdb','-nx','-batch','-ex','set print frame-arguments none','-ex','bt 15',shutil.which('dotnet'),str(p)],stdout=out,stderr=subprocess.STDOUT,timeout=30,check=False)
     except subprocess.TimeoutExpired: print('gdb timeout',file=out)
