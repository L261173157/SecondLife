"""Check the full two-day graphical run against its isolated llama.cpp log."""
import re
import sys
from pathlib import Path

def audit(client, server):
    def check(ok, reason):
        if not ok:
            raise ValueError(reason)

    def fields(line):
        return dict(re.findall(r'(\w+)=([\w.]+)',line))

    check('SOAK_START seconds=7200' in client and 'display=(1920, 1080)' in client,'configuration')
    check(not any(s in client for s in ('ERROR:', 'SOAK_FAIL', 'Exception')), 'runtime error')
    rows=[fields(line) for line in client.splitlines() if line.startswith('SOAK minute=')]
    check(len(rows)==120,'minute count')
    prev=0
    for minute, row in enumerate(rows,1):
        check(int(row['minute'])==minute and int(row['draws'])>prev,'render loop')
        prev=int(row['draws'])
        check(abs(float(row['active'])-float(row['utc']))<5 and abs(minute*60-float(row['utc']))<10,'clock')
        check(int(row['count'])+int(row['pending'])==minute*500//30 and int(row['overdue'])==0,'task accounting')
    check(re.findall(r'SOAK_SAVE second=(\d+) residents=500',client)==['3600','7200'],'daily SQLite restore')
    final,=[fields(s) for s in client.splitlines() if s.startswith('SOAK_DONE')]
    check(final['ok']=='True' and int(final['count'])==2000 and 7200<=float(final['utc'])<=7210,'completion')
    times=[]
    for line in server.splitlines():
        if 'release:' in line and 'stop processing:' in line:
            m,s,ms,us=map(int,line.split()[0].split('.'))
            times.append(m*60+s+ms/1000+us/1e6)
    check(len(times)==server.count('launch_slot_:')==2000 and 'truncated = 1' not in server,'inference count')
    gaps=[b-a for a,b in zip(times,times[1:])]
    check(min(gaps)>=0 and max(gaps)<10,'inference interruption')
    print('PASS',final,'draws',prev,'max gap',round(max(gaps),3),
          'worst minute P95',max(float(r['p95']) for r in rows),'max frame',max(float(r['max']) for r in rows))

if __name__=='__main__':
    audit(*(Path(p).read_text() for p in sys.argv[1:]))
