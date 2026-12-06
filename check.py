"""Verify sample output and malformed inputs with an already built project."""
import json
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory

ROOT = Path(__file__).resolve().parent
COMMAND = ["dotnet", str(ROOT / "bin/Release/net8.0/App.dll")]


def run(path, expected_code=0):
    result = subprocess.run([*COMMAND, str(path)], cwd=ROOT, text=True, capture_output=True, timeout=20)
    assert result.returncode == expected_code, (result.returncode, result.stdout, result.stderr)
    return json.loads(result.stdout) if expected_code == 0 else result.stderr.strip()


def variant(data, expected_code=0):
    with TemporaryDirectory() as directory:
        path = Path(directory) / "input.json"
        path.write_text(json.dumps(data), encoding="utf-8")
        return run(path, expected_code)


sample = json.loads((ROOT / "sample.json").read_text(encoding="utf-8"))
report = run(ROOT / "sample.json")
assert variant({}, 2), "Expected a clear error for missing input fields"

assert report["events"] == 8
assert report["confirmed"] == 1
assert report["released"] == 1
assert report["expiredConfirmations"] == 1
assert [finding["code"] for finding in report["findings"]] == [
    "confirmation_after_expiry", "seat_unavailable", "hold_released"
]
assert report["findings"][0]["atUtc"] == report["findings"][0]["expiresAtUtc"]
events = sample["events"]
before_cutoff = {**events[1], "at": "2026-01-01T05:04:59.9999999-05:00"}
assert variant({"events": [events[0], before_cutoff]})["confirmed"] == 1
late_after_replacement = {**events[1], "at": "2026-01-01T10:05:01Z"}
assert variant({"events": [events[0], events[2], late_after_replacement, events[3]]})["confirmed"] == 1
wrong_seat = {**before_cutoff, "seat": "12B"}
assert variant({"events": [events[0], wrong_seat]})["findings"][0]["code"] == "unknown_hold"
assert "predates" in variant({"events": [events[1], events[0]]}, 2)
assert "offset" in variant({"events": [{**events[0], "at": "2026-01-01T10:00:00"}]}, 2)
assert variant({"events": []})["events"] == 0
print("Sample, edge case and invalid input checks passed.")
