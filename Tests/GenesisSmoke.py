"""Run the macOS client against an isolated local model stub."""
import http.server
import json
import os
import subprocess
import threading

class Model(http.server.BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def do_POST(self):
        if self.headers.get('Transfer-Encoding') == 'chunked':
            body = bytearray()
            while size := int(self.rfile.readline(), 16):
                body.extend(self.rfile.read(size))
                self.rfile.readline()
            self.rfile.readline()
        else:
            body = self.rfile.read(int(self.headers['Content-Length']))
        data = json.loads(body)
        context = json.loads(data['prompt'])
        if isinstance(context, int):
            reply = dict(Terrain='河谷', Street='南街', County='松县', Route='水路',
                         Product='茶', Trades=['船家','木匠','茶商','农户'], Families=110, Wealth=1000)
        elif 'Family' in context:
            reply = dict(Event='春汛', Response='修船', Family=context['Family'], Loan=0, Repayment=0)
        else:
            reply = dict(Text='渡口人家')
        body = json.dumps(dict(response=json.dumps(reply))).encode()
        self.send_response(200)
        self.send_header('Content-Length', str(len(body)))
        self.end_headers()
        self.wfile.write(body)

with http.server.HTTPServer(('127.0.0.1', 0), Model) as server:
    threading.Thread(target=server.serve_forever, daemon=True).start()
    env = {k:v for k,v in os.environ.items() if not k.startswith('SL_')}
    env.update(SL_ENDPOINT=f'http://127.0.0.1:{server.server_port}/api/generate',
               SL_MODEL='fixture', SL_WORLD_SEED='123', SL_MAX_REQUESTS='132')
    result = subprocess.run([os.getenv('SL_TEST_APP','./Play.command'),'--headless','--quit-after','800','--','--memory'],
                            env=env, capture_output=True, text=True, timeout=45)
    print(result.stdout, result.stderr)
    result.check_returncode()
    assert 'GENESIS_READY residents=388' in result.stdout
