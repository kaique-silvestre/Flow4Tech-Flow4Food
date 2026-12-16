#!/usr/bin/env python3
"""Print the dotnet test filter for one shard of the integration tests (F4-0246).

Usage: dotnet test ... --list-tests --filter <integration filter> | shard-test-classes.py <shard> <total>

These tests are independent: each one starts its own PostgreSQL container (IAsyncLifetime per test),
so a shard may take any subset, even half of a partial class. Methods are dealt greedily, heaviest
first (a theory counts one per row, each row starts a container), to the shard with the least load.
The split is deterministic, so every shard computes the same partition from the same list and no test
is lost or run twice. Exact match (=) on the method name: a theory row shares its method's name.
"""
import sys
from collections import Counter

shard, total = int(sys.argv[1]), int(sys.argv[2])
if not 1 <= shard <= total:
    sys.exit(f"shard {shard} outside 1..{total}")

weight = Counter()
for line in sys.stdin:
    line = line.strip()
    if line.startswith("Flow4Tech."):
        weight[line.split("(", 1)[0]] += 1  # a theory row repeats the method with its arguments

if len(weight) < total * 10:
    sys.exit(f"only {len(weight)} tests listed for {total} shards: the list is wrong, refusing to run a partial suite")

load = [0] * total
mine = []
for name, n in sorted(weight.items(), key=lambda kv: (-kv[1], kv[0])):
    i = min(range(total), key=lambda k: (load[k], k))
    load[i] += n
    if i == shard - 1:
        mine.append(name)

print(f"shard {shard}/{total}: {len(mine)} methods, {load[shard - 1]} rows (loads {load})", file=sys.stderr)
print("|".join(f"FullyQualifiedName={m}" for m in sorted(mine)))
