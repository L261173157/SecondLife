"""Check a graphical soak, one minute or two full days, against its isolated llama.cpp log."""
import argparse
import re
from pathlib import Path

ERRORS = ('ERROR:', 'SOAK_FAIL', 'Exception', 'SOAK_CLOSE')


def fields(line):
    return dict(re.findall(r'(\w+)=([\w.]+)', line))


def releases(server):
    times = []
    for line in server.splitlines():
        if 'release:' in line and 'stop processing:' in line:
            m, s, ms, us = map(int, line.split()[0].split('.'))
            times.append(m * 60 + s + ms / 1000 + us / 1e6)
    return times


def audit(client, server, minute=False, memory=None):
    seconds, minutes, requests = (60, 1, 16) if minute else (7200, 120, 2000)

    def check(ok, reason):
        if not ok:
            raise ValueError(reason)

    start = re.search(r'^SOAK_START seconds=(\d+) .*?target=\((\d+), (\d+)\) mode=(\w+) screen=(\d+) window_screen=(\d+) max_scale=([\d.]+)', client, re.M)
    check(start and int(start[1]) == seconds and (start[2], start[3]) == ('1920', '1080'), 'configuration')
    scale = float(start[7]) if start else 0
    check(start and start[4] == ('fullscreen' if scale == 1 else 'windowed'), 'configuration')
    # The reference panel is the 1920x1080 display at 1x; the window itself may sit on another screen.
    panel = [line for line in client.splitlines() if line.startswith(f'SOAK_SCREEN index={start[5] if start else -1} ')]
    check(len(panel) == 1 and ' points=(1920, 1080) scale=1 ' in f' {panel[0]} ', 'reference panel')
    ready = [line for line in client.splitlines() if line.startswith('SOAK_DISPLAY phase=ready')]
    check(len(ready) == 1, 'display settled')
    ready = f' {ready[0]} ' if ready else ''
    # Godot reports window pixels at the largest screen scale, so points shrink as the scale grows.
    check(' display=(1920, 1080) ' in ready and f' mode={start[4].capitalize()} ' in ready
          and f' points=({int(1920 / scale)}, {int(1080 / scale)}) ' in ready, 'display settled')
    texture = re.search(r' viewport=\((\d+), (\d+)\)', ready)
    check(texture and int(texture[2]) == 1080 and 0 < int(texture[1]) <= 1920, 'display settled')
    check(not any(s in client for s in ERRORS), 'runtime error')
    rows = [fields(line) for line in client.splitlines() if line.startswith('SOAK minute=')]
    check(len(rows) == minutes, 'minute count')
    prev = 0
    for number, row in enumerate(rows, 1):
        check(int(row['minute']) == number and int(row['draws']) > prev, 'render loop')
        # Godot skips rendering while the window is covered or on another desktop.
        check(int(row['draws']) - prev >= int(row['frames']) * .9, 'drawing')
        prev = int(row['draws'])
        check(abs(float(row['active']) - float(row['utc'])) < 5 and abs(number * 60 - float(row['utc'])) < 10, 'clock')
        check(int(row['second']) >= number * 60 and abs(float(row['active']) - int(row['second'])) < 10
              and int(row['count']) + int(row['pending']) == number * 500 // 30 and int(row['overdue']) == 0, 'task accounting')
    check(minute or re.findall(r'SOAK_SAVE second=(\d+) residents=500', client) == ['3600', '7200'], 'daily SQLite restore')
    done = [fields(s) for s in client.splitlines() if s.startswith('SOAK_DONE')]
    check(len(done) == 1 and done[0].get('ok') == 'True' and int(done[0]['count']) == requests
          and seconds <= float(done[0]['utc']) <= seconds + 10, 'completion')
    times = releases(server)
    check(len(times) == server.count('launch_slot_:') == requests and 'truncated = 1' not in server, 'inference count')
    check(len(times) >= 2, 'inference count')
    gaps = [b - a for a, b in zip(times, times[1:])]
    check(min(gaps) >= 0 and max(gaps) < 10, 'inference interruption')
    peak = 0
    if memory is not None:
        peak = max([int(line.split()[-1]) for line in memory.splitlines() if line.strip()] or [0]) // 1024
    drawn = [int(b['draws']) - int(a['draws']) for a, b in zip([{'draws': '0'}, *rows], rows)]
    print(f"PASS minutes={minutes} requests={requests} draws={prev} render={texture[1]}x{texture[2]} "
          f"worstDrawRatio={min(d / int(r['frames']) for d, r in zip(drawn, rows)):.2f} "
          f"maxGap={max(gaps):.2f} tail={float(done[0]['utc']) - seconds:.2f} "
          f"clockLag={max(float(r['utc']) - 60 * int(r['minute']) for r in rows):.2f} "
          f"worstMinuteP95={max(float(r['p95']) for r in rows):.2f} maxFrame={max(float(r['max']) for r in rows):.2f} "
          f"peakQueue={done[0]['peakQueue']} maxWait={done[0]['wait']} clientPeakMiB={done[0]['peakMiB']} modelPeakMiB={peak}")
    return True


def stamp(t):
    m, rest = divmod(t, 60)
    s, frac = divmod(rest, 1)
    ms = int(frac * 1000)
    us = int((frac * 1000 - ms) * 1000)
    return f'{int(m)}.{int(s):02d}.{ms:03d}.{us:03d}'


def synthetic(minute=False):
    """A clean pair of logs for either duration, with one decision per 3.6 s like the paced scheduler."""
    seconds, minutes, requests = (60, 1, 16) if minute else (7200, 120, 2000)
    client = ['Godot Engine v4.4.1.stable.mono.official - https://godotengine.org',
              'SOAK_SCREEN index=0 size=(3840, 2160) points=(1920, 1080) scale=1 usable=3840x1920+3024+60',
              'SOAK_SCREEN index=1 size=(3024, 1964) points=(1512, 982) scale=2 usable=3024x1898+0+66',
              f'SOAK_START seconds={seconds} audio=CoreAudio target=(1920, 1080) mode=windowed screen=0 window_screen=1 max_scale=2 billing=off slots=8',
              'SOAK_DISPLAY phase=init mode=Windowed screen=0/2 screen=(3840, 2160) panel=(1920, 1080) scale=1 '
              'usable=3840x1920+3024+60 display=(1920, 1080) points=(960, 540) visible=(1120, 700) stretch=1.543',
              'SOAK_DISPLAY phase=ready mode=Windowed screen=1/2 screen=(3024, 1964) panel=(3024, 1964) scale=2 '
              'usable=3024x1898+0+66 display=(1920, 1080) points=(960, 540) visible=(1120, 700) stretch=1.543 frames=124 '
              'viewport=(1728, 1080)']
    for m in range(1, minutes + 1):
        client.append(f'SOAK minute={m} utc={m * 60 - .08:.2f} active={m * 60 - .08:.2f} second={m * 60} '
                      f'count={m * 500 // 30} pending=0 running=0 overdue=0 frames=3600 draws={m * 3590} p95=17.00 max=40.00 mib=400')
        if m * 60 in (3600, 7200):
            client.append(f'SOAK_SAVE second={m * 60} residents=500')
    client.append(f'SOAK_DONE ok=True utc={seconds + .05:.2f} active={seconds + .03:.2f} count={requests} peakQueue=1 wait=0 peakMiB=420')
    events = []
    for i in range(requests):
        events.append((i * 3.6 + 1.5, f'I slot launch_slot_: id {i % 8} | task {i} | processing task, is_child = 0'))
        events.append((i * 3.6 + 2.7, f'I slot      release: id {i % 8} | task {i} | stop processing: n_tokens = 700, truncated = 0'))
    server = [f'{stamp(t)} {text}' for t, text in sorted(events)]
    return client, server


def selftest():
    """Counter-examples: every damaged log must be refused, and the untouched pair must pass."""
    def shift(line, delta):
        head, rest = line.split(' ', 1)
        m, s, ms, us = (int(x) for x in head.split('.'))
        return f'{stamp(m * 60 + s + ms / 1000 + us / 1e6 + delta)} {rest}'

    def rows_of(client):
        return [i for i, line in enumerate(client) if line.startswith('SOAK minute=')]

    def edit_row(client, number, pattern, value):
        index = rows_of(client)[number - 1]
        client[index] = re.sub(pattern, value, client[index])
        return client

    def reorder(client):
        a, b = rows_of(client)[10], rows_of(client)[11]
        client[a], client[b] = client[b], client[a]
        return client

    def missing_minute(client):
        del client[rows_of(client)[60]]
        return client

    def missing_request(server):
        index = next(i for i, line in enumerate(server) if 'release:' in line and '| task 700 |' in line)
        del server[index]
        del server[next(i for i, line in enumerate(server) if 'launch_slot_:' in line and '| task 700 |' in line)]
        return server

    def server_order(server):
        index = next(i for i, line in enumerate(server) if 'release:' in line and '| task 700 |' in line)
        server[index - 2], server[index] = server[index], server[index - 2]
        return server

    def server_gap(server):
        index = next(i for i, line in enumerate(server) if 'release:' in line and '| task 700 |' in line)
        return server[:index] + [shift(line, 11) if 'release:' in line else line for line in server[index:]]

    def truncated(server):
        return [line.replace('truncated = 0', 'truncated = 1') if '| task 700 |' in line else line for line in server]

    def ready_line(client, old, new):
        return [line.replace(old, new) if 'phase=ready' in line else line for line in client]

    cases = [
        ('minute-order', 'render loop', reorder, None),
        ('draw-regress', 'render loop', lambda c: edit_row(c, 20, r'draws=\d+', 'draws=1'), None),
        ('missing-minute', 'minute count', missing_minute, None),
        ('missing-request', 'inference count', None, missing_request),
        ('server-order', 'inference interruption', None, server_order),
        ('server-gap', 'inference interruption', None, server_gap),
        ('truncated', 'inference count', None, truncated),
        ('ok-false', 'completion', lambda c: [line.replace('ok=True', 'ok=False') for line in c], None),
        ('missing-done', 'completion', lambda c: [line for line in c if not line.startswith('SOAK_DONE')], None),
        ('count-short', 'completion', lambda c: [line.replace('count=2000 peakQueue', 'count=1999 peakQueue') for line in c], None),
        ('late-done', 'completion', lambda c: [line.replace('utc=7200.05', 'utc=7250.05') for line in c], None),
        ('fail-after-done', 'runtime error', lambda c: c + ['SOAK_FAIL reason=drift second=7200 utc=7200.10 active=7200.10 count=2000 pending=0 running=0 last=none head=none error=none'], None),
        ('window-closed', 'runtime error', lambda c: c + ['SOAK_CLOSE second=100'], None),
        ('engine-error', 'runtime error', lambda c: ['ERROR: Condition "x" is true.'] + c, None),
        ('clock-gap', 'clock', lambda c: edit_row(c, 45, r'utc=[\d.]+', 'utc=2745.00'), None),
        ('task-count', 'task accounting', lambda c: edit_row(c, 30, r'count=\d+', 'count=531'), None),
        ('world-drift', 'task accounting', lambda c: edit_row(c, 100, r'second=\d+', 'second=5970'), None),
        ('window-hidden', 'drawing', lambda c: edit_row(c, 21, r'draws=\d+', f'draws={20 * 3590 + 17 * 60}'), None),
        ('display-fallback', 'display settled', lambda c: ready_line(c, 'display=(1920, 1080)', 'display=(1920, 932)'), None),
        ('mode-mismatch', 'display settled', lambda c: ready_line(c, 'mode=Windowed', 'mode=Fullscreen'), None),
        ('missing-ready', 'display settled', lambda c: [line for line in c if 'phase=ready' not in line], None),
        ('missing-save', 'daily SQLite restore', lambda c: [line for line in c if not line.startswith('SOAK_SAVE second=3600 ')], None),
        ('panel-not-1x', 'reference panel', lambda c: [line.replace('points=(1920, 1080) scale=1', 'points=(1920, 1080) scale=2') for line in c], None),
        ('missing-panel', 'reference panel', lambda c: [line for line in c if not line.startswith('SOAK_SCREEN index=0 ')], None),
    ]
    audit('\n'.join(synthetic(True)[0]), '\n'.join(synthetic(True)[1]), minute=True)
    client, server = synthetic()
    audit('\n'.join(client), '\n'.join(server))
    for name, reason, edit_client, edit_server in cases:
        c, s = list(client), list(server)
        if edit_client:
            c = edit_client(c)
        if edit_server:
            s = edit_server(s)
        try:
            audit('\n'.join(c), '\n'.join(s))
        except ValueError as e:
            if str(e) != reason:
                raise AssertionError(f'{name}: refused as {e} instead of {reason}')
        else:
            raise AssertionError(f'{name}: accepted')
    print(f'SELF-TEST PASS cases={len(cases)}')


if __name__ == '__main__':
    p = argparse.ArgumentParser()
    p.add_argument('--minute', action='store_true')
    p.add_argument('--self-test', action='store_true')
    p.add_argument('client', nargs='?', type=Path)
    p.add_argument('server', nargs='?', type=Path)
    p.add_argument('memory', nargs='?', type=Path)
    args = p.parse_args()
    if args.self_test:
        selftest()
    else:
        audit(args.client.read_text(), args.server.read_text(), args.minute,
              args.memory.read_text() if args.memory else None)
