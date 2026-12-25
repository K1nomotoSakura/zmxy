import json
import base64
import struct
import tempfile
import threading
import unittest
from pathlib import Path
from urllib.request import Request, urlopen
from urllib.error import HTTPError
from offline_server import make_server


class OfflineServerTests(unittest.TestCase):
    def test_restore_rejects_truncated_or_corrupted_amf_before_changing_disk(self):
        name=b'zmxy3_offline_v1'
        body=b'TCSO\x00\x04\x00\x00\x00\x00'+struct.pack('>H',len(name))+name+b'\x00\x00\x00\x03'
        body+=b'\x0bslots\x0a\x0b\x01\x01\x00'  # SOL with an empty dynamic slots object.
        raw=b'\x00\xbf'+struct.pack('>I',len(body))+body
        def backup(value):
            return {'version':1,'storage':{'127.0.0.1//zmxy3_offline_v1':base64.b64encode(value).decode()}}
        with tempfile.TemporaryDirectory() as folder:
            server=make_server(0,folder)
            thread=threading.Thread(target=server.serve_forever,daemon=True);thread.start()
            base='http://127.0.0.1:'+str(server.server_port)
            try:
                def restore(value):
                    return urlopen(Request(base+'/api/restore',json.dumps(backup(value)).encode(),
                                           {'Content-Type':'application/json','Origin':base}))
                self.assertEqual(restore(raw).status,200)
                before=(Path(folder)/'current.json').read_bytes()
                for invalid in (raw[:10],raw[:-1],raw[:-3]+b'\xff\xff\x00',raw+b'garbage'):
                    with self.subTest(size=len(invalid)):
                        with self.assertRaises(HTTPError) as error:restore(invalid)
                        self.assertEqual(error.exception.code,400)
                        self.assertEqual((Path(folder)/'current.json').read_bytes(),before)
                self.assertFalse(list(Path(folder).glob('backup-*.json')))
            finally:
                server.shutdown();server.server_close();thread.join()

    def test_snapshots_keep_previous_save_and_invalid_input_cannot_overwrite_it(self):
        with tempfile.TemporaryDirectory() as folder:
            server = make_server(0, folder)
            thread = threading.Thread(target=server.serve_forever, daemon=True)
            thread.start()
            try:
                base = 'http://127.0.0.1:' + str(server.server_port)
                def save(data):
                    return urlopen(Request(base + '/api/storage', json.dumps(data).encode(),
                                           {'Content-Type': 'application/json', 'Origin': base}))
                first = {'version': 1, 'storage': {'test-save': 'first'}}
                second = {'version': 1, 'storage': {'test-save': 'second'}}
                save(first).close(); save(second).close()
                backups = list(Path(folder).glob('backup-*.json'))
                self.assertEqual(len(backups), 1)
                self.assertEqual(json.loads(backups[0].read_text()), first)
                with self.assertRaises(HTTPError):
                    save({'version': 1, 'storage': {'test-save': 123}})
                self.assertEqual(json.load(urlopen(base + '/api/storage')), second)
                with self.assertRaises(HTTPError) as error:
                    urlopen(base + '/game/%2e%2e/%2e%2e/offline_server.py')
                self.assertEqual(error.exception.code, 404)
                # Statistics can be discarded locally, without generating network errors.
                self.assertEqual(urlopen(base + '/remote/tjapi.rzxt.4399doc.com/zmweb_zmxy3_heartBeat.gif').status, 204)
            finally:
                server.shutdown(); server.server_close(); thread.join()

    def test_backup_survives_server_restart_and_rejects_invalid_data(self):
        with tempfile.TemporaryDirectory() as folder:
            saves = Path(folder)
            server = make_server(0, saves)
            thread = threading.Thread(target=server.serve_forever, daemon=True)
            thread.start()
            base = 'http://127.0.0.1:' + str(server.server_port)
            payload = {'version': 1, 'storage': {'test-save': 'amf-base64'}}
            request = Request(base + '/api/storage', json.dumps(payload).encode(),
                              {'Content-Type': 'application/json', 'Origin': base})
            self.assertEqual(urlopen(request).status, 200)
            with self.assertRaises(HTTPError) as error:
                urlopen(Request(base + '/api/storage', b'{"storage":[]}',
                                {'Content-Type': 'application/json'}))
            self.assertEqual(error.exception.code, 400)
            server.shutdown(); server.server_close(); thread.join()
            server = make_server(0, saves)
            thread = threading.Thread(target=server.serve_forever, daemon=True)
            thread.start()
            base = 'http://127.0.0.1:' + str(server.server_port)
            self.assertEqual(json.load(urlopen(base + '/api/storage')), payload)
            with self.assertRaises(HTTPError) as error:
                urlopen(Request(base + '/api/storage', json.dumps(payload).encode(),
                                {'Content-Type': 'application/json', 'Origin': 'https://example.com'}))
            self.assertEqual(error.exception.code, 403)
            server.shutdown(); server.server_close(); thread.join()


if __name__ == '__main__':
    unittest.main()
