# Generates obj/Lang_table.cs for one language.
# i18n/strings.json = the Russian source strings (as written in the C# sources, escapes included);
# i18n/<lang>.txt   = one translation per line, same order. Leading/trailing spaces are copied from the
# Russian string, so they don't have to be typed.
import json, sys, os
lang, out = sys.argv[1], sys.argv[2]
here = os.path.dirname(os.path.abspath(__file__))
keys = json.load(open(os.path.join(here, "strings.json")))
pairs = []
if lang != "ru":
    lines = open(os.path.join(here, lang + ".txt"), encoding="utf-8").read().split("\n")
    if lines and lines[-1] == "": lines.pop()
    if len(lines) != len(keys):
        sys.exit("%s.txt has %d lines, expected %d" % (lang, len(lines), len(keys)))
    for k, v in zip(keys, lines):
        v = v.strip()
        lead = k[:len(k) - len(k.lstrip(" "))]; trail = k[len(k.rstrip(" ")):]
        pairs.append((k, lead + v.replace('"', '\\"') + trail))
with open(out, "w", encoding="utf-8") as f:
    f.write("namespace MacTools { public static partial class Lang { static readonly string[] Pairs = {\n")
    for k, v in pairs:
        f.write('  "' + k + '", "' + v + '",\n')
    f.write("}; } }\n")
