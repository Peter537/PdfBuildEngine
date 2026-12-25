from __future__ import annotations

import argparse
from collections import defaultdict
from hashlib import sha256
from pathlib import Path
from posixpath import dirname, join, normpath
import re
import xml.etree.ElementTree as ET


PAGES = {
    "composition.md": "Document composition",
    "rendering.md": "Rendering, assets and diagnostics",
    "persistence.md": "Templates, archives and reproduction",
}


def type_page(name):
    if re.match(r"Pdf(?:Archive|Bind|Bound|Persist|Recorded|RenderSettings|Repro|Runtime|Saved|Template)", name):
        return "persistence.md"
    if re.match(r"(?:IPdf|Pdf(?:Asset|Diagnostic|Engine|ImageFormat|Layout|Limits|Render|Version))", name):
        return "rendering.md"
    return "composition.md"


def anchor(identifier):
    return "member-" + sha256(identifier.encode()).hexdigest()[:16]


def type_anchor(name):
    return "type-" + name.casefold()


def referenced_name(identifier):
    name = identifier[2:].split("(", 1)[0].removeprefix("PdfBuildEngine.")
    return name.replace("#ctor", "constructor")


def render_element(element, locations):
    if element is None:
        return ""
    def inline(node):
        if node.tag in ("c", "paramref", "typeparamref"):
            return "`" + (node.get("name") or "".join(node.itertext()).strip()) + "`"
        if node.tag in ("see", "seealso"):
            if uri := node.get("href"):
                return f"[{''.join(node.itertext()).strip() or uri}]({uri})"
            if word := node.get("langword"):
                return "`" + word + "`"
            identifier = node.get("cref", "")
            text = "".join(node.itertext()).strip() or referenced_name(identifier)
            if path := locations.get(identifier):
                return f"[`{text}`]({path})"
            return "`" + text + "`"
        return (node.text or "") + "".join(inline(child) + (child.tail or "") for child in node)
    return " ".join(inline(element).split())


def exported_types(path):
    result = {}
    for line in path.read_text(encoding="utf-8-sig").splitlines():
        if line.startswith("PdfBuildEngine."):
            name = line.removeprefix("PdfBuildEngine.")
            result[name] = []
        elif line.startswith("  "):
            result[name].append(line.strip())
    if not result or any(not signatures for signatures in result.values()):
        raise ValueError("The public API baseline is incomplete.")
    return result


def generate(xml, api):
    signatures = exported_types(api)
    members = {}
    for entry in ET.parse(xml).getroot().findall("./members/member"):
        identifier = entry.attrib["name"]
        if identifier.startswith(("T:PdfBuildEngine.", "M:PdfBuildEngine.", "P:PdfBuildEngine.", "F:PdfBuildEngine.", "E:PdfBuildEngine.")):
            members[identifier] = entry
    owner = defaultdict(list)
    locations = {}
    for name in sorted(signatures):
        namespace = "PdfBuildEngine." + name
        type_id = "T:" + namespace
        page = type_page(name)
        locations[type_id] = f"{page}#{type_anchor(name)}"
        for identifier in members:
            if identifier[2:].startswith(namespace + ".") and "." not in identifier[3 + len(namespace):].split("(", 1)[0]:
                owner[name].append(identifier)
                locations[identifier] = f"{page}#{anchor(identifier)}"
    expected_comments = {identifier for identifier in members if identifier in locations}
    seen_comments = set()
    index = ["# API reference", "", "Find a type by name or browse by task.", "",
             "[First PDF](../getting-started.md) · [Recipes](../usage.md) · [Saved definitions](../persistence.md)", ""]
    outputs = {}
    for page, title in PAGES.items():
        names = [name for name in sorted(signatures) if type_page(name) == page]
        index.extend([f"## {title}", ""])
        index.extend(f"- [{name}]({locations['T:PdfBuildEngine.' + name]})" for name in names)
        index.append("")
        lines = [f"# {title}", "", "[API reference index](README.md)", ""]
        for name in names:
            namespace = "PdfBuildEngine." + name
            type_id = "T:" + namespace
            type_definition = members.get(type_id)
            lines.extend([f'<a id="{type_anchor(name)}"></a>', "", f"## {name}", ""])
            if type_definition is not None:
                seen_comments.add(type_id)
                if intro := render_element(type_definition.find("summary"), locations):
                    lines.extend([intro, ""])
                if remarks := render_element(type_definition.find("remarks"), locations):
                    lines.extend([remarks, ""])
                parameters = [item for item in type_definition if item.tag in ("param", "typeparam")]
                for param in parameters:
                    lines.append(f"- `{param.attrib['name']}` — {render_element(param, locations)}")
                if parameters:
                    lines.append("")
            for identifier in sorted(owner[name]):
                seen_comments.add(identifier)
                member = members[identifier]
                member_name = referenced_name(identifier).removeprefix(name + ".")
                lines.extend([f'<a id="{anchor(identifier)}"></a>', "", f"### {member_name}", ""])
                summary = render_element(member.find("summary"), locations)
                inherited = member.find("inheritdoc")
                if summary:
                    lines.extend([summary, ""])
                elif inherited is not None:
                    lines.extend(["See the inherited member contract.", ""])
                for detail in member:
                    value = render_element(detail, locations)
                    if detail.tag == "remarks" and value:
                        lines.extend([value, ""])
                    elif detail.tag in ("param", "typeparam"):
                        lines.append(f"- `{detail.attrib['name']}` — {value}")
                    elif detail.tag in ("returns", "value"):
                        lines.append(f"- {detail.tag.capitalize()} — {value}")
                    elif detail.tag == "exception":
                        lines.append(f"- `{referenced_name(detail.attrib['cref'])}` — {value}")
                if lines[-1]:
                    lines.append("")
            lines.extend(["<details>", "<summary>Public signatures</summary>", "", "```text"])
            lines.extend(signatures[name])
            lines.extend(["```", "", "</details>", ""])
        outputs[page] = "\n".join(lines)
    if seen_comments != expected_comments:
        raise ValueError("The generated reference omits mapped XML comments.")
    outputs["README.md"] = "\n".join(index)
    return outputs


def verify_links(folder, outputs):
    for name, contents in outputs.items():
        for target in re.findall(r"\]\(([^)]+)\)", contents):
            if "://" in target:
                continue
            relative, _, fragment = target.partition("#")
            if relative in outputs:
                if fragment and f'id="{fragment}"' not in outputs[relative]:
                    raise ValueError(f"{name} has a missing target {target}.")
            elif not (folder / relative).resolve().is_file():
                raise ValueError(f"{name} has a missing file {target}.")


def verify_package_links(entries):
    """Check links in the shipped guides against package paths and anchors."""
    for path, contents in entries.items():
        if not path.endswith(".md"):
            continue
        markdown = contents.decode("utf-8-sig")
        for target in re.findall(r"\]\(([^)]+)\)", markdown):
            if re.match(r"[a-zA-Z][a-zA-Z0-9+.-]*:|//", target):
                continue
            relative, _, fragment = target.partition("#")
            destination = normpath(join(dirname(path), relative)) if relative else path
            if destination not in entries:
                raise ValueError(f"{path} has a missing package link {target}.")
            if fragment:
                document = entries[destination].decode("utf-8-sig")
                anchors = set(re.findall(r'<a id="([^"]+)">', document))
                headings = re.findall(r"^#{1,6} +(.+)$", document, re.MULTILINE)
                anchors.update(re.sub(r"[^\w -]", "", heading.strip().casefold()).replace(" ", "-")
                               for heading in headings)
                if fragment not in anchors:
                    raise ValueError(f"{path} has a missing package anchor {target}.")


def verify_nuget_readme(entries):
    """Check gallery-safe README destinations and links inside the extracted package."""
    readme = entries["README.md"].decode("utf-8-sig")
    prefix = "https://github.com/Peter537/PdfBuildEngine/blob/main/"

    def package_destination(match):
        target = match[1]
        if target.startswith("#"):
            return match[0]
        if not target.startswith(prefix):
            raise ValueError(f"The NuGet readme needs a canonical repository link for {target}.")
        return "](" + target.removeprefix(prefix) + ")"

    local_readme = re.sub(r"\]\(([^)]+)\)", package_destination, readme)
    verify_package_links({**entries, "README.md": local_readme.encode("utf-8")})


def main():
    parser = argparse.ArgumentParser(description="Generate the public Markdown API reference.")
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    root = Path(__file__).resolve().parents[2]
    folder = root / "docs/reference"
    api = root / "docs/api-0.1.0.txt"
    outputs = generate(root / "src/PdfBuildEngine/bin/Release/net10.0/PdfBuildEngine.xml", api)
    verify_links(folder, outputs)
    if not args.check:
        folder.mkdir(exist_ok=True)
    for name, contents in outputs.items():
        path = folder / name
        if args.check:
            if path.read_text(encoding="utf-8") != contents:
                raise ValueError(f"The generated reference is stale at {path.name}.")
        else:
            path.write_text(contents, encoding="utf-8", newline="\n")
    types = exported_types(api)
    print(f"Reference verified for {len(types)} types and {sum(map(len, types.values()))} member signatures.")


if __name__ == "__main__":
    main()
