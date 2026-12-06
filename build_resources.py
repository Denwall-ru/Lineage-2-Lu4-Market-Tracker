"""Build the tracker catalog and copy its referenced icons."""
import argparse
import json
import shutil
from pathlib import Path


TRACKED_IDS = (
    set(range(1864, 1896))  # Raw materials and crafted components
    | set(range(1458, 1463))  # Crystals D–S
    | set(range(2130, 2135))  # Gemstones D–S
    | {4039, 4040, 4041, 5549}  # Mold materials and metallic thread
    | {4037}  # Master Coin
    | set(range(729, 733)) | set(range(947, 963))  # Normal and crystal enchant scrolls
    | set(range(6569, 6579))  # Blessed enchant scrolls
)


def read_rows(folder, filename):
    return json.loads((folder / filename).read_text(encoding="utf-8-sig"))["items"]


def write_rows(folder, filename, rows):
    (folder / filename).write_text(
        json.dumps({"items": rows}, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8",
    )


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path, help="Folder with Wiki JSON and icons/")
    parser.add_argument("output", type=Path, help="Separate output folder")
    args = parser.parse_args()
    if args.source.resolve() == args.output.resolve():
        parser.error("Use a separate output folder.")

    catalog = [row for row in read_rows(args.source, "catalog.json")
               if int(row["id"]) in TRACKED_IDS]
    mappings = [row for row in read_rows(args.source, "icon_mapping.json")
                if int(row["id"]) in TRACKED_IDS]
    if {int(row["id"]) for row in catalog} != TRACKED_IDS:
        parser.error("The source catalog is missing required item IDs.")
    if len(catalog) != len(TRACKED_IDS) or len(mappings) != len(TRACKED_IDS):
        parser.error("Expected one catalog record and one icon mapping per item.")

    files = {row["icon"] for row in mappings}
    equipment_path = args.source / "equipment.json"
    equipment = read_rows(args.source, "equipment.json") if equipment_path.is_file() else None
    if equipment is not None:
        files.update(row["icon"] for row in equipment if row.get("icon"))
    crafting_path = args.source / "crafting.json"
    if crafting_path.is_file():
        recipes = json.loads(crafting_path.read_text(encoding="utf-8-sig"))["recipes"]
        files.update(recipe["icon"] for recipe in recipes if recipe.get("icon"))
    crafting_icons_path = args.source / "craft_icons.json"
    if crafting_icons_path.is_file():
        files.update(item["icon"] for item in read_rows(args.source, "craft_icons.json"))
    for name in files:
        if Path(name).name != name or not (args.source / "icons" / name).is_file():
            parser.error(f"Missing or invalid icon: {name}")
    icons = args.output / "icons"
    icons.mkdir(parents=True, exist_ok=True)
    for name in sorted(files):
        shutil.copy2(args.source / "icons" / name, icons / name)
    write_rows(args.output, "catalog.json", catalog)
    write_rows(args.output, "icon_mapping.json", mappings)
    if equipment is not None:
        write_rows(args.output, "equipment.json", equipment)
    if crafting_path.is_file():
        shutil.copy2(crafting_path, args.output / "crafting.json")
    if crafting_icons_path.is_file():
        shutil.copy2(crafting_icons_path, args.output / "craft_icons.json")
    print(f"Items: {len(catalog) + len(equipment or [])}. Icon files: {len(files)}.")


if __name__ == "__main__":
    main()
