"""Exercise policy replay without a filesystem fixture, process, or network."""
import contextlib
import io
import json
from pathlib import Path
import sys
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
from lab import replay


def rule(slot, target="PROXY"):
    return {"slot": slot, "target": target}


def sample():
    return {
        "schema": replay.SCHEMA,
        "source": "desktop",
        "before": {"fallback": "DIRECT", "rules": [rule(4, "REJECT"), rule(2)]},
        "after": {"fallback": "PROXY", "rules": [rule(4, "REJECT"), rule(2)]},
        "expected": [rule(1), rule(2), rule(3), rule(4, "REJECT")],
    }


def encode(obj):
    return json.dumps(obj).encode("ascii")


class ReplayChecks(unittest.TestCase):
    def run_cli(self, obj, *args):
        stdout, stderr = io.StringIO(), io.StringIO()
        data = io.BytesIO(encode(obj))
        with patch.object(Path, "is_file", return_value=True), patch.object(
            Path, "open", return_value=data
        ) as open_file, patch.object(replay.kernel_lab, "_check_config") as check, (
            contextlib.redirect_stdout(stdout)
        ), contextlib.redirect_stderr(stderr):
            code = replay.main(["fixture.json", *args])
        open_file.assert_called_once_with("rb")
        check.assert_not_called()
        return code, stdout.getvalue(), stderr.getvalue()

    def test_static_report_and_shared_sparse_names(self):
        code, output, errors = self.run_cli(sample(), "--show")
        self.assertEqual((code, errors), (0, ""))
        self.assertIn("静态往返校验", output)
        self.assertIn("前后目标变化 2/4", output)
        self.assertIn("before 回退命中 2 个槽位（DIRECT），槽位 1、3", output)
        self.assertIn("after 回退命中 2 个槽位（PROXY），槽位 1、3", output)
        self.assertIn("after 期望不符 0/4", output)
        self.assertEqual(output.count("rd004.exe"), 4)
        self.assertEqual(output.count("rd002.exe"), 4)
        self.assertNotIn("rd001.exe", output)
        self.assertNotIn("rd003.exe", output)
        self.assertNotIn("rd004.exe", self.run_cli(sample())[1])

    def test_pair_uses_verified_bytes_and_stops_on_first_failure(self):
        trial = replay.parse(encode(sample()))
        image = "sha256:" + "c" * 64
        for engine in ("mihomo", "sing-box"):
            with patch.object(replay.kernel_lab, "_check_config") as run, contextlib.redirect_stdout(io.StringIO()):
                self.assertEqual(replay.report(trial, engine=engine, image=image), 0)
                self.assertEqual([call.args for call in run.call_args_list], [
                    (replay.round_trip(policy)[engine], engine, image) for policy in (trial.before, trial.after)])
                run.reset_mock()
                run.side_effect = replay.kernel_lab.Refused("mock failure")
                with self.assertRaisesRegex(replay.kernel_lab.Refused, "before"):
                    replay.report(trial, engine=engine, image=image)
                self.assertEqual(run.call_count, 1)

    def test_optional_and_core_exit_codes(self):
        obj = sample()
        obj["after"]["rules"][0]["target"] = "DIRECT"
        code, output, _ = self.run_cli(obj)
        self.assertEqual(code, 1)
        self.assertIn("槽位 4 期望 REJECT，实际 DIRECT", output)
        obj["after"]["rules"].append(rule(1, "REJECT"))
        code, output, _ = self.run_cli(obj)
        self.assertEqual(code, 3)
        self.assertIn("槽位 1 期望 PROXY，实际 REJECT", output)

    def test_demo_opt_in(self):
        obj = dict(sample(), source="demo")
        code, output, errors = self.run_cli(obj)
        self.assertEqual((code, output), (2, ""))
        self.assertIn("--allow-demo", errors)
        self.assertEqual(self.run_cli(obj, "--allow-demo")[0], 0)

    def test_schema_and_bounds(self):
        obj = sample()
        invalid = [
            {},
            dict(obj, source="user"),
            dict(obj, schema="RouteDeck.PolicyTrial/2"),
            dict(obj, filename="user.exe"),
            dict(obj, before={"fallback": "DIRECT", "rules": [], "active": True}),
            dict(obj, before={"fallback": "REJECT", "rules": []}),
            dict(obj, before={"fallback": "DIRECT", "rules": [rule(i) for i in range(1, 34)]}),
            dict(obj, after={"fallback": "PROXY", "rules": [rule(0)]}),
            dict(obj, after={"fallback": "PROXY", "rules": [rule(81)]}),
            dict(obj, after={"fallback": "PROXY", "rules": [rule(True)]}),
            dict(obj, after={"fallback": "PROXY", "rules": [rule(1.0)]}),
            dict(obj, after={"fallback": "PROXY", "rules": [rule(2, False)]}),
            dict(obj, after={"fallback": "PROXY", "rules": [rule(2), rule(2)]}),
            dict(obj, after={"fallback": "PROXY", "rules": [dict(rule(2), enabled=False)]}),
            dict(obj, expected=[rule(1), rule(2)]),
            dict(obj, expected=[rule(i) for i in range(1, 18)]),
            dict(obj, expected=[rule(2), rule(1), rule(3)]),
            dict(obj, expected=[rule(1), rule(2), rule(3, "DIRECT")]),
            dict(obj, expected=obj["expected"] + [rule(2)]),
            dict(obj, expected=obj["expected"] + [rule(6)]),
        ]
        for case in invalid:
            with self.subTest(case=case), self.assertRaises(replay.kernel_lab.Refused):
                replay.parse(encode(case))

    def test_strict_json_and_byte_limit(self):
        raw = encode(sample())
        invalid = (
            b"\xff", b"[" * 2000, b" " * replay.MAX_BYTES + raw,
            raw.replace(b'"source":', b'"source":"demo","source":', 1),
            raw.replace(b'"slot":', b'"slot":99,"slot":', 1),
            raw.replace(b'"slot": 4', b'"slot": ' + b"1" * 5000, 1),
        )
        for data in invalid:
            with self.subTest(size=len(data)), self.assertRaises(replay.kernel_lab.Refused):
                replay.parse(data)
        self.assertEqual(replay.parse(raw.ljust(replay.MAX_BYTES)).slots, 4)

    def test_full_union_and_empty_rules(self):
        obj = sample()
        obj["before"]["rules"] = [rule(i) for i in range(17, 49)]
        obj["after"]["rules"] = [rule(i) for i in range(49, 81)]
        obj["expected"] = [rule(i) for i in range(1, 17)]
        trial = replay.parse(encode(obj))
        self.assertEqual(trial.slots, 80)
        self.assertIn(b"rd080.exe", replay.round_trip(trial.after)["mihomo"])
        obj["before"]["rules"] = []
        obj["after"]["rules"] = []
        self.assertEqual(self.run_cli(obj)[0], 0)

    def test_round_trip_validates_both_formats(self):
        policy = replay.parse(encode(sample())).before
        configs = replay.synthesize(policy)
        for engine, original, replacement in (
            ("sing-box", b'"action": "reject"', b'"action": "route"'),
            ("sing-box", b'"final": "DIRECT"', b'"final": "PROXY"'),
            ("mihomo", b"  - MATCH,DIRECT", b"  - MATCH,DIRECT\n  - MATCH,PROXY"),
            ("mihomo", b"rd004.exe,REJECT", b"rd004.exe,DIRECT"),
        ):
            corrupted = dict(configs)
            self.assertIn(original, corrupted[engine])
            corrupted[engine] = corrupted[engine].replace(original, replacement)
            with self.subTest(engine=engine, replacement=replacement), patch.object(
                replay, "synthesize", return_value=corrupted
            ), self.assertRaises(replay.kernel_lab.Refused):
                replay.round_trip(policy)


if __name__ == "__main__":
    unittest.main()
