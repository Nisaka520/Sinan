"""Offline schema and CLI tests for check_insight.py."""
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

SCRIPTS = Path(__file__).resolve().parents[1] / 'scripts'
sys.path.insert(0, str(SCRIPTS))
from check_insight import validate


def report():
    ids = 'baseline recovery adapter dns tcp ipv6 udp egress domain service resources trend'.split()
    return {
        'schema': 'RouteDeck.Insight/1', 'source': 'desktop', 'readOnly': True,
        'checks': [{'id': key, 'status': 'ok'} for key in ids],
    }


def encode(data):
    return json.dumps(data).encode('utf-8')


class InsightReportTests(unittest.TestCase):
    def test_valid_sources(self):
        data = report()
        self.assertEqual(validate(encode(data)), data)
        data['source'] = 'demo'
        with self.assertRaises(ValueError):
            validate(encode(data))
        self.assertEqual(validate(encode(data), allow_demo=True), data)

    def test_invalid_fields(self):
        bad = [
            dict(report(), device='private'), dict(report(), schema='RouteDeck.Harness/1'),
            dict(report(), readOnly=1), dict(report(), source=['desktop']),
            dict(report(), checks={}), dict(report(), checks=report()['checks'][1:]),
        ]
        missing = report()
        del missing['source']
        bad.append(missing)
        for status in (True, None, 1, [], {}, 'OK', ' ok'):
            data = report()
            data['checks'][0]['status'] = status
            bad.append(data)
        for row in ({'id': 'adapter', 'status': 'ok'}, {'id': 'baseline'},
                    {'id': 'baseline', 'status': 'ok', 'address': 'private'}, None):
            data = report()
            data['checks'][0] = row
            bad.append(data)
        for data in bad:
            with self.subTest(data=data), self.assertRaises(ValueError):
                validate(encode(data))

    def test_invalid_bytes(self):
        raw = encode(report())
        for value in (b'', b'\xff', raw[:-1], raw + b'{}', raw + b' ' * 4096,
                      raw.replace(b'"source":', b'"source": "desktop", "source":'),
                      raw.replace(b'"status":', b'"status": "ok", "status":', 1),
                      raw.replace(b'true', b'NaN')):
            with self.subTest(value=value[:80]), self.assertRaises(ValueError):
                validate(value)

    def test_cli_statuses(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / 'insight.json'
            for status, code in (('ok', 0), ('review', 1), ('unknown', 1),
                                 ('blocked', 3), ('invalid', 2)):
                data = report()
                data['checks'][0]['status'] = status
                path.write_bytes(encode(data))
                result = subprocess.run([sys.executable, str(SCRIPTS / 'check_insight.py'), str(path)],
                                        capture_output=True, check=False)
                self.assertEqual(result.returncode, code)


if __name__ == '__main__':
    unittest.main()
