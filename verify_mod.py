"""Read-only static QA for Focus Forge. Run python work/verify_mod.py [mod_dir] [total_count]."""
import argparse
import codecs
from pathlib import Path
import re
import sys
import unicodedata


def check(ok, issue):
    if not ok:
        raise ValueError(issue)


def read(path):
    return path.read_text(encoding="utf-8-sig")


class Block(list):
    def all(self, key):
        return [value for name, _, value in self if key == name]

    def one(self, key):
        values = self.all(key)
        check(len(values) == 1, f"Expected one {key}, found {len(values)}")
        return values[0]

    def walk(self):
        for key, op, value in self:
            yield key, op, value
            if isinstance(value, Block):
                yield from value.walk()


def parse(text):
    """Strict subset. Preserve sequence, duplicate keys and comparison operators."""
    tokens = re.findall(r'"[^"\r\n]*"|[a-zA-Z0-9_.-]+|\S', text)
    idx = 0

    def peek():
        return tokens[idx] if idx < len(tokens) else ""

    def pop():
        nonlocal idx
        v = peek()
        check(v, "Unexpected end of file, possibly an unmatched '{'")
        idx += 1
        return v

    def block(depth=0, filters=False):
        out = Block()
        check(depth <= 22, "Excessively nested script")
        while peek() and peek() != "}":
            key = pop()
            check(re.fullmatch(r"[A-Za-z_]\w*", key), f"Invalid script token {key!r}")
            if filters:
                check(key.startswith("FOCUS_FILTER_"), f"Invalid filter {key}")
                out.append((key, "", None))
                continue
            op = pop()
            check(op in ("=", ">", "<"), f"Invalid operator after {key}")
            val = pop()
            if val == "{":
                check(op == "=", f"Unexpected operator in {key}")
                val = block(depth + 1, key == "search_filters")
            else:
                check(re.fullmatch(r'[A-Za-z0-9_.-]+|"[A-Za-z0-9_.-]+"', val), f"Invalid value for {key}")
                val = val.strip('"')
            out.append((key, op, val))
        if depth:
            check(pop() == "}", "Missing closing brace")
        return out

    result = block()
    check(idx == len(tokens), "Unmatched closing brace")
    return result


def localisation(base, language):
    files = list((base / "localisation" / language).glob("*.yml"))
    check(len(files) == 1, f"Expected one {language} translation file")
    src = files[0]
    check(src.name.endswith(f"_l_{language}.yml"), "Incorrect localisation file suffix")
    raw = src.read_bytes()
    check(raw.startswith(codecs.BOM_UTF8), f"Missing UTF-8 BOM in {src.name}")
    lines = raw.decode("utf-8-sig").splitlines()
    check(lines and lines[0] == "l_" + language + ":", f"Bad language in {src.name}")
    result = {}
    for n, line in enumerate(lines[1:], 2):
        if not line.strip():
            continue
        row = re.fullmatch(r' +([A-Za-z_]\w*):\d* +"([^"]+)"', line)
        check(row, f"Bad localisation row {src.name}:{n}")
        key, value = row.groups()
        check(key not in result, f"Duplicate translation key {key}")
        check(value.strip() and not re.search(r"[\\\[\]{}§£@#|$<>]|sk-[\w-]{15,}|https?://", value)
              and all(not unicodedata.category(c).startswith("C") for c in value), f"Unsafe text in {key}")
        result[key] = value
    return result


def verify_gfx(game, names):
    pending = names.copy()
    for file in (game / "interface").rglob("*.gfx"):
        if not pending:
            break
        src = file.read_text(encoding="utf-8-sig", errors="replace")
        if not any(name in src for name in pending):
            continue
        for sprite in re.findall(r"\bspriteType\s*=\s*\{([^{}]*)\}", re.sub(r"#.*", "", src), re.I):
            name = re.search(r'\bname\s*=\s*"?(\w+)', sprite, re.I)
            if name and name[1] in pending:
                path = re.search(r'\btexturefile\s*=\s*"([^"]+)"', sprite, re.I)
                check(path and (game / path[1]).is_file(), f"Missing texture for {name[1]}")
                pending.remove(name[1])
    check(not pending, "Undefined sprite(s): " + ", ".join(sorted(pending)))


ALLOWED = set("""
    add_political_power add_stability add_war_support add_manpower army_experience air_experience
    navy_experience add_tech_bonus name category bonus uses if limit else any_owned_state is_core_of
    is_controlled_by is_coastal free_building_slots building size include_locked include_constructions
    random_owned_controlled_state add_extra_state_shared_building_slots add_building_construction
    type level instant_build add_popularity ideology popularity set_politics ruling_party elections_allowed
    set_party_name long_name set_cosmetic_tag has_government create_country_leader desc picture expire traits
    custom_effect_tooltip hidden_effect
""".split())
SOV_ONLY = set("""
    has_country_flag SOV_remove_paranoia_effect has_idea remove_ideas check_variable
    set_variable force_update_dynamic_modifier
""".split())
TRANSITION = {"add_popularity", "set_politics", "set_cosmetic_tag", "create_country_leader", "set_party_name"}
PARTIES = {"communism", "democratic", "fascism", "neutrality"}
BUILDINGS = {"industrial_complex", "arms_factory", "air_base", "dockyard"}
BOUNDS = {"add_political_power": 75, "add_stability": .06, "add_war_support": .07, "add_manpower": 10000,
          "army_experience": 25, "air_experience": 25, "navy_experience": 25, "level": 2,
          "add_extra_state_shared_building_slots": 1, "popularity": .25, "bonus": .5, "uses": 1}


def verify(folder, count, game, expected_tag=None, anarchism=False):
    check(count % 6 == 0 and 12 <= count <= 60, "Expected total count 12..60, divisible by 6")
    n = count // 6
    files = list((folder / "common" / "national_focus").glob("*.txt"))
    check(len(files) == 1, "Expected exactly one focus file")
    raw = read(files[0])
    check(raw.isascii() and "@" not in raw, "Unexpected prose or unsubstituted placeholder in script")
    root = parse(raw)
    check(len(root) == 1, "Unexpected top-level statement")
    tree = root.one("focus_tree")
    check(all(k in {"id", "country", "default", "reset_on_civilwar", "initial_show_position",
                     "continuous_focus_position", "focus"} for k, _, _ in tree), "Unknown tree field")
    country = tree.one("country")
    mod = country.one("modifier")
    tag = mod.one("tag")
    check(re.fullmatch("[A-Z]{3}", tag) and (not expected_tag or expected_tag == tag), "Wrong country")
    check(re.search(rf"(?m)^\s*{tag}\s*=", read(game / "common/country_tags/00_countries.txt")), "Unknown country")
    check(country.one("factor") == "0" and int(mod.one("add")) > 10 and tree.one("default") == "no",
          "Invalid tree priority or selection")
    prefix = "FF_" + tag
    ids = [f"{prefix}_{i:02}" for i in range(1, count + 1)]
    check(tree.one("id") == prefix + "_tree", "Incorrect tree ID")
    check(tree.one("initial_show_position").one("focus") == ids[0], "Wrong initial focus")
    nodes = tree.all("focus")
    check(len(nodes) == count, f"Expected {count} focuses, found {len(nodes)}")
    required = set(ids + [i + "_desc" for i in ids] + [tree.one("id")])
    gfx, seen, positions = set(), set(), set()
    variables = set(re.findall(r"set_variable\s*=\s*\{\s*(SOV_\w+)", read(game / "history/countries/SOV - Soviet union.txt")))
    categories = set(re.findall(r"(?m)^\s*(\w+)\s*(?:#.*)?$", read(game / "common/technology_tags/00_technology.txt")))
    filters = set(re.findall(r"FOCUS_FILTER_\w+", read(game / "common/national_focus/soviet.txt") +
                             read(game / "common/national_focus/generic.txt")))
    council = False
    for node in nodes:
        key = node.one("id")
        check(key in ids and key not in seen, f"Unexpected or duplicate focus ID {key}")
        seen.add(key)
        i = ids.index(key)
        branch, row = divmod(i, n)
        expected = (3 * (branch - 1), n + row) if branch else (6, row)
        point = (int(node.one("x")), int(node.one("y")))
        check(point == expected and point not in positions, f"Invalid or overlapping coordinates for {key}")
        positions.add(point)
        parent = ids[n - 1 if branch and not row else i - 1] if i else None
        check(node.all("prerequisite") == ([[("focus", "=", parent)]] if parent else []), f"Broken prerequisite for {key}")
        check(node.one("cost") in {"5", "7", "10"}, f"Bad duration for {key}")
        check(node.one("ai_will_do") == [("factor", "=", "1")], f"Missing AI weight for {key}")
        check(len(node) == 8 + bool(parent), f"Unexpected field for {key}")
        check(node.one("search_filters") and all(k in filters for k, _, _ in node.one("search_filters")), f"Bad filter on {key}")
        gfx.add(node.one("icon"))
        reward = node.one("completion_reward")
        check(reward, f"Empty reward for {key}")
        for k, op, v in reward.walk():
            sov_var = tag == "SOV" and k in variables
            check(k in ALLOWED or (tag == "SOV" and k in SOV_ONLY) or sov_var, f"Unexpected effect/field {k} on {key}")
            check(op == "=" or sov_var or k == "size", f"Invalid comparison for {k}")
            if sov_var:
                check(v == "0", f"Unexpected variable value on {key}")
            if k in BOUNDS:
                check(abs(float(v)) <= BOUNDS[k], f"Reward {k} outside allowed range on {key}")
            if k in TRANSITION:
                check(i == n - 1, f"Political change outside final political focus on {key}")
            if k in {"custom_effect_tooltip", "name", "long_name", "desc"}:
                required.add(v)
            if k == "set_cosmetic_tag":
                required.update(v + s + d for s in [""] + ["_" + p for p in PARTIES] for d in ("", "_DEF"))
            if k in {"has_government", "ruling_party"}:
                check(v in PARTIES, f"Invalid political group on {key}")
            if k == "create_country_leader":
                council = v.one("ideology") == "anarchism" and reward.one("set_politics").one("ruling_party") == "neutrality"
                check(council, "Anarchist council not linked to neutrality")
                gfx.add(v.one("picture"))
            if k == "category":
                check(v in categories, f"Unknown research category {v}")
            if k in {"type", "building"}:
                check(v in BUILDINGS, f"Invalid building type on {key}")
            if k == "remove_ideas":
                check(v in {"trotskyite_plot_nsb", "SOV_politicized_military"}, f"Unexpected spirit removal {v}")
    check(not anarchism or council, "Anarchist leader missing")
    translations = [localisation(folder, lang) for lang in ("russian", "english")]
    for loc in translations:
        check(set(loc) == required, "Missing or orphan translation(s): " + ", ".join(sorted(set(loc) ^ required)))
        check(len({loc[f].casefold() for f in ids}) == count, "Duplicate focus name")
        check(all(len(loc[f]) <= 55 and len(loc[f+"_desc"]) <= 420 for f in ids), "Overlong localisation")
    verify_gfx(game, gfx)
    print(f"OK {tag}: {count} unique focuses, {count-1} prerequisites, 6x{n} layout, "
          f"{len(gfx)} sprite(s) with textures, {len(required)} keys x 2 languages. Static checks only.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("path", nargs="?", type=Path, default=Path(__file__).parent / "teststage")
    parser.add_argument("total", nargs="?", type=int, default=24)
    parser.add_argument("--count", type=int)
    parser.add_argument("--game", type=Path, default=Path(r"C:\Program Files (x86)\Steam\steamapps\common\Hearts of Iron IV"))
    parser.add_argument("--tag")
    parser.add_argument("--anarchism", action="store_true")
    args = parser.parse_args()
    try:
        verify(args.path, args.total if args.count is None else args.count, args.game, args.tag, args.anarchism)
    except (OSError, ValueError, TypeError, AttributeError, IndexError) as error:
        sys.exit(f"FAIL: {error}")
