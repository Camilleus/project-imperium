#!/usr/bin/env python3
"""Prints the per-class manifest (class -> passed cases) from TRX results; review the diff before committing it."""
import json
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent))
from check_test_count import class_counts  # noqa: E402

total: dict = {}
for trx in sorted(Path(sys.argv[1]).rglob("*.trx")):
    for owner, n in class_counts(trx).items():
        total[owner] = total.get(owner, 0) + n
print(json.dumps(dict(sorted(total.items())), indent=2))
