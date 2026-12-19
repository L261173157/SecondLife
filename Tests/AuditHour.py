"""Reconcile a 500-resident paced test with the dedicated llama.cpp server log."""
import argparse
import re
from pathlib import Path


def audit(client, server):
    rows = re.findall(r'^wall=([\d.]+) second=(\d+) pending=(\d+) count=(\d+)$', client, re.M)
    if len(rows) != 60:
        raise ValueError(f'expected 60 samples, found {len(rows)}')
    for minute, (wall, second, pending, count) in enumerate(rows, 1):
        if int(second) != 60 * minute or abs(float(wall) - int(second)) > 1:
            raise ValueError(f'clock deviation at minute {minute}')
        if int(count) + int(pending) != int(second) * 500 // 1800:
            raise ValueError(f'work mismatch at minute {minute}')
    final = re.search(r'^DONE n=500 days=0 tasks=1000 elapsed=([\d.]+)s peakMB=(\d+)$', client, re.M)
    stats = re.search(r'^realtime=3600 peakQueue=(\d+) maxWait=(\d+) tail=([\d.]+)s$', client, re.M)
    if not final or not stats or float(final[1]) < 3600:
        raise ValueError('missing completion or incomplete hour')
    times = []
    for line in server.splitlines():
        if 'release:' not in line or 'stop processing:' not in line:
            continue
        minute, second, ms, us = map(int, line.split()[0].split('.'))
        times.append(60 * minute + second + ms / 1000 + us / 1_000_000)
    if len(times) != 1000 or server.count('launch_slot_:') != 1000 or 'truncated = 1' in server:
        raise ValueError('unexpected model request count or truncation')
    gaps = [b - a for a,b in zip(times,times[1:])]
    utc = re.search(r'^utcElapsed=([\d.]+)$', client, re.M)
    if not utc or abs(float(utc[1])-float(final[1]))>1 or max(gaps)>10 or min(gaps)<0:
        raise ValueError('unverified continuity: check UTC, active time and server gaps')
    print(f'PASS active seconds={final[1]} samples={len(rows)} requests={len(times)} clientMiB={final[2]}')
    print(f'peakQueue={stats[1]} maxWait={stats[2]} drainSeconds={stats[3]}')
    print(f'serverSpan={times[-1]-times[0]:.2f}s maxGap={max(gaps):.2f}s gapsOver10s={sum(g>10 for g in gaps)}')


if __name__ == '__main__':
    p=argparse.ArgumentParser()
    p.add_argument('client', type=Path)
    p.add_argument('server', type=Path)
    args=p.parse_args()
    audit(args.client.read_text(), args.server.read_text())
