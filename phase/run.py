import os,sys,time,subprocess,json,resource
from pathlib import Path
os.chdir(Path(__file__).resolve().parent)
def run(name,mode,args,limit):
 cmd=['dotnet',*args]
 if mode:
  cmd=['dotnet','../rill/tools/race/bin/race.dll','--verbose','--stop-on-deadlock','--json',name+'.json']+(['--delay=100'] if mode==2 else [])+args
 cmd=['timeout','-k','5',str(limit)]+cmd
 with open(name+'.log','w') as out:
  start=time.monotonic()
  p=subprocess.Popen(cmd,stdout=out,stderr=subprocess.STDOUT)
  peak=0
  while True:
   pid,status,usage=os.wait4(p.pid,os.WNOHANG)
   if pid: break
   rss=0
   for f in Path('/proc').glob('[0-9]*/stat'):
    try:
     fields=f.read_text().rsplit(')',1)[1].split()
     if int(fields[2])==p.pid: rss+=int(fields[21])*os.sysconf('SC_PAGE_SIZE')//1024
    except (OSError,ValueError,IndexError): pass
   peak=max(peak,rss)
   time.sleep(.1)
  p.returncode=os.waitstatus_to_exitcode(status)
  row=dict(name=name,cmd=cmd,seconds=round(time.monotonic()-start,3),peakKiB=usage.ru_maxrss,groupKiB=peak,exit=p.returncode)
  print(row,flush=True)
  with open('runs.ndjson','a') as f: print(json.dumps(row),file=f)
classes=['Prosody.Tests.Unit.'+x for x in ['EventHandlerBridgeCancellationTests','DisposalTests','ProsodyClientSendTests']]
for workload in sys.argv[1:]:
 if workload=='controls':
  for i in range(3):
   for j in range(3):
    mode=(i+j)%3
    for case in ['race','safe','dead']:
     run(case+str(i)+'-'+str(mode),mode,['control/bin/Debug/net10.0/Control.dll',case],5 if not mode and case=='dead' else 45)
  continue
 tree='guard' if workload=='guard' else 'prosody-cs'
 dll=f'../{tree}/test/Prosody.Tests/bin/Debug/net10.0/Prosody.Tests.dll'
 args=[dll,'--output','Detailed','--filter-class',*classes]
 if workload=='solo': args=['Solo/bin/Debug/net10.0/Solo.dll','--output','Detailed']
 if workload=='plain': args=['Plain/bin/Debug/net10.0/Plain.dll']
 if workload in ['oldclass','newclass','throwclass']:
  args=[dll.replace('../prosody-cs/', '../'+{'oldclass':'prosody-cs','newclass':'guard','throwclass':'throw'}[workload]+'/'),'--output','Detailed','--filter-class','Prosody.Tests.Unit.ClassifierTrial']
 if workload=='live': args=[dll,'--output','Detailed','--filter-class','Prosody.Tests.Unit.CallbackTrial','--show-live-output','on']
 for i in range(3):
  for j in range(3):
   mode=(i+j)%3
   run(workload+str(i)+'-'+str(mode),mode,args,90)
