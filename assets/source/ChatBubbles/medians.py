"""Build-time only. Extract the original stroke medians, invert Y for screen coordinates."""
import json, sys
with open(sys.argv[1], encoding="utf8") as source, open(sys.argv[2], "w", encoding="utf8",newline="\n") as out:
    for row in source:
        s = json.loads(row)
        print(s["character"], *(" ".join(f"{x} {-y}" for x,y in path) for path in s["medians"]), sep="\t", file=out)
