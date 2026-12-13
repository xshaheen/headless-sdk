#!/usr/bin/env python3
"""Fail when a branch changes the public MSBuild surface of the SDK packages.

The packages ship no assembly, so their public API is the names a consumer can set, read, or hook:
the properties and items set or read, and the targets declared, in each package's build/,
buildMultiTargeting/, and sdk/ folders. A name starting with an underscore is private by MSBuild convention and ignored. Any
added or removed public name fails, and so does a package added or removed under src/, because a
consumer may rely on every one of them and a new one is a contract the owner has to accept. A
rename counts as a removal plus an addition.

The check compares names, not behavior. A changed default, condition, or analyzer setting passes,
so the report lists the surface files that changed with no name change for a person to review.

Two comparisons, both read from git history so the branch cannot edit its own baseline:
  branch                the head against its merge base with --base: what this branch changes.
  release precondition  the head against the last release tag: what a release cut from this head
                        would ship. When only this one fails, main already holds unreleased surface
                        changes that the branch does not make.

The head is the working tree, so uncommitted edits count; the report says when there are any.

Exit codes: 0 pass; 1 the branch changes the surface; 2 the check could not run (no release tag,
an unresolvable base, unreadable XML), which fails closed; 3 only the release precondition failed.
--gate is the local gate's form: exit 3 becomes a warning and 0, because a branch cannot fix what
main already holds, and --intended turns exit 1 into 0 for a change its author means to make, still
printing every name. Standard library only.

Usage: python3 eng/tools/api_check.py [--base origin/main] [--gate [--intended]]
"""

from __future__ import annotations

import argparse
import os
import re
import subprocess
import sys
import xml.etree.ElementTree as ET
from collections import defaultdict
from dataclasses import dataclass, field
from pathlib import Path
from typing import Callable

SURFACE_FOLDERS = ("build", "buildmultitargeting", "sdk")
SURFACE_SUFFIXES = (".props", ".targets")
# MinVer reads bare version tags only (0.4.3, never v0.4.3), so a prefixed tag is not a release.
# $(Name), $(Name.Length), $(Name.Replace(...)); not property functions such as $([System.IO.Path]::...).
PROPERTY_READ = re.compile(r"\$\(\s*([A-Za-z_]\w*)")
ITEM_READ = re.compile(r"@\(\s*([A-Za-z_]\w*)")
RELEASE_TAG = re.compile(r"^(\d+)\.(\d+)\.(\d+)(?:-([0-9A-Za-z.-]+))?$")


class CheckError(Exception):
    """The comparison cannot be made; the check fails closed with this message."""


@dataclass(frozen=True, order=True)
class Name:
    package: str
    kind: str  # property, property read, item, item read, or target
    name: str


@dataclass
class Surface:
    packages: set[str] = field(default_factory=set)
    # Each public name with the files that declare it, so a report can point at them.
    names: dict[Name, set[str]] = field(default_factory=lambda: defaultdict(set))
    # Surface file path -> content, to tell which files changed without a name change.
    files: dict[str, bytes] = field(default_factory=dict)


@dataclass
class Comparison:
    title: str
    added: dict[Name, set[str]]
    removed: dict[Name, set[str]]
    new_packages: set[str]
    removed_packages: set[str]
    changed_files: list[str]

    @property
    def failed(self) -> bool:
        return bool(self.added or self.removed or self.new_packages or self.removed_packages)


def git(*args: str, binary: bool = False) -> bytes | str:
    result = subprocess.run(["git", *args], capture_output=True, text=not binary)
    if result.returncode != 0:
        err = result.stderr if isinstance(result.stderr, str) else result.stderr.decode(errors="replace")
        raise CheckError(f"git {' '.join(args)} failed: {err.strip()}")
    return result.stdout


def package_of(path: str) -> str | None:
    """The package a src/<package>/... path belongs to; folders starting with _ are shared, not packages."""
    parts = path.split("/")
    if len(parts) < 3 or parts[0] != "src" or parts[1].startswith("_"):
        return None
    return parts[1]


def is_package_project(path: str) -> bool:
    parts = path.split("/")
    return len(parts) == 3 and package_of(path) is not None and parts[2] == f"{parts[1]}.csproj"


def is_surface_file(path: str) -> bool:
    parts = path.split("/")
    return (
        len(parts) >= 4
        and package_of(path) is not None
        and parts[2].lower() in SURFACE_FOLDERS
        and path.lower().endswith(SURFACE_SUFFIXES)
    )


def local_name(tag: str) -> str:
    return tag.rsplit("}", 1)[-1]


def public_names(path: str, content: bytes) -> list[tuple[str, str]]:
    """(kind, name) for every public property and item type the file sets or reads, and every target it declares.

    Reads count because many consumer opt-outs (DisableSupportBannedSymbols, for one) have no
    default: the SDK only tests them in a condition, so dropping that read breaks the consumer's
    setting as surely as deleting a declared property would. A read is its own kind, apart from a
    set, so deleting a declaration fails even while other files still read the name. Comments are
    not read.
    """
    try:
        root = ET.fromstring(content)
    except ET.ParseError as error:
        raise CheckError(f"{path} is not valid XML: {error}") from error
    found: list[tuple[str, str]] = []
    for element in root.iter():
        tag = local_name(element.tag) if isinstance(element.tag, str) else ""
        if tag == "PropertyGroup":
            found += [("property", local_name(child.tag)) for child in element if isinstance(child.tag, str)]
        elif tag in ("ItemGroup", "ItemDefinitionGroup"):
            found += [("item", local_name(child.tag)) for child in element if isinstance(child.tag, str)]
        elif tag == "Target" and element.get("Name"):
            found.append(("target", element.get("Name", "")))
        for text in (element.text or "", *element.attrib.values()):
            found += [("property read", name) for name in PROPERTY_READ.findall(text)]
            found += [("item read", name) for name in ITEM_READ.findall(text)]
    return [(kind, name) for kind, name in found if not name.startswith("_")]


def build_surface(paths: list[str], read: Callable[[str], bytes]) -> Surface:
    surface = Surface()
    for path in paths:
        if is_package_project(path):
            surface.packages.add(package_of(path) or "")
    for path in paths:
        package = package_of(path)
        if not is_surface_file(path) or package not in surface.packages:
            continue
        content = read(path)
        surface.files[path] = content
        for kind, name in public_names(path, content):
            surface.names[Name(package, kind, name)].add(path)
    return surface


def surface_at(ref: str) -> Surface:
    listing = str(git("ls-tree", "-r", "-z", "--name-only", ref, "--", "src/"))
    return build_surface(listing.split("\0"), lambda path: bytes(git("show", f"{ref}:{path}", binary=True)))


def surface_of_working_tree(root: Path) -> Surface:
    listing = str(git("ls-files", "-z", "--cached", "--others", "--exclude-standard", "--", "src/"))
    paths = [path for path in listing.split("\0") if path and (root / path).is_file()]
    return build_surface(paths, lambda path: (root / path).read_bytes())


def known(name: Name) -> tuple[str, str, str]:
    """A name's identity whether a file sets or reads it."""
    return (name.package, name.kind.removesuffix(" read"), name.name)


def compare(title: str, baseline: Surface, head: Surface) -> Comparison:
    # Removals stay per kind, so deleting a declaration fails while other files still read the name.
    # An addition counts only for a name the baseline neither set nor read: guarding an existing
    # default with Condition="'$(X)' == ''", or giving a read-only knob a default, adds no name.
    baseline_known = {known(name) for name in baseline.names}
    return Comparison(
        title=title,
        added={name: files for name, files in head.names.items() if known(name) not in baseline_known},
        removed={name: files for name, files in baseline.names.items() if name not in head.names},
        new_packages=head.packages - baseline.packages,
        removed_packages=baseline.packages - head.packages,
        changed_files=sorted(
            path
            for path in baseline.files.keys() | head.files.keys()
            if baseline.files.get(path) != head.files.get(path)
        ),
    )


def last_release_tag() -> str:
    def key(tag: str) -> tuple:
        major, minor, patch, pre = RELEASE_TAG.match(tag).groups()  # type: ignore[union-attr]
        # A release sorts after its prereleases (1.0.0-rc.1 < 1.0.0).
        return (int(major), int(minor), int(patch), pre is None, pre or "")

    tags = [tag for tag in str(git("tag", "--merged", "HEAD")).splitlines() if RELEASE_TAG.match(tag)]
    if not tags:
        raise CheckError(
            "no release tag (a bare version such as 0.11.2) is reachable from HEAD, so the release "
            "precondition has no baseline. Run: git fetch --tags origin"
        )
    return max(tags, key=key)


def resolve_merge_base(base: str) -> str:
    try:
        return str(git("merge-base", base, "HEAD")).strip()
    except CheckError as error:
        raise CheckError(f"cannot find the merge base with {base}; fetch it or pass --base: {error}") from error


def report(comparison: Comparison) -> list[str]:
    lines = [f"{comparison.title}: {'FAIL' if comparison.failed else 'pass'}"]
    for package in sorted(comparison.new_packages):
        lines.append(f"  {package}: new package")
    for package in sorted(comparison.removed_packages):
        lines.append(f"  {package}: package removed")
    for verb, names in (("removed", comparison.removed), ("added", comparison.added)):
        for name in sorted(names):
            if name.package in comparison.new_packages | comparison.removed_packages:
                continue
            where = ", ".join(sorted(path.split("/", 2)[2] for path in names[name]))
            lines.append(f"  {name.package}: {name.kind} {name.name} {verb} ({where})")
    return lines


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--base", default="origin/main", help="branch whose merge base judges this branch")
    parser.add_argument("--gate", action="store_true", help="local gate form: unreleased changes on main only warn")
    parser.add_argument("--intended", action="store_true", help="with --gate: report the branch's surface change without failing")
    args = parser.parse_args()
    if args.intended and not args.gate:
        print("api-check: --intended needs --gate; the plain check always fails on a surface change", file=sys.stderr)
        return 2

    try:
        root = Path(str(git("rev-parse", "--show-toplevel")).strip())
        # git reads pathspecs relative to the working directory, so run every command from the root.
        os.chdir(root)
        merge_base = resolve_merge_base(args.base)
        tag = last_release_tag()
        head_sha = str(git("rev-parse", "HEAD")).strip()
        dirty = bool(str(git("status", "--porcelain", "--", "src/")).strip())
        head = surface_of_working_tree(root)
        branch = compare(f"Branch against merge base {merge_base[:12]} with {args.base}", surface_at(merge_base), head)
        release = compare(f"Release precondition against last release tag {tag}", surface_at(tag), head)
    except CheckError as error:
        print(f"api-check: cannot run: {error}", file=sys.stderr)
        return 2

    print(
        "api-check: public MSBuild names (properties and items set or read, targets declared) in each package's build/, "
        "buildMultiTargeting/, and sdk/ folders, plus the package list; names starting with _ are private."
    )
    print(f"Head: {head_sha[:12]}{' plus uncommitted changes under src/' if dirty else ''}")
    for comparison in (branch, release):
        print("\n".join(report(comparison)))

    print(
        "Not covered: the check sees names, not behavior. A changed default, condition, import, or "
        "analyzer setting passes it."
    )
    if branch.changed_files:
        print("Surface files this branch changed; review their behavior by hand:")
        print("\n".join(f"  {path}" for path in branch.changed_files))

    if branch.failed:
        if args.intended:
            print("api-check: surface change accepted by API_CHANGE=intended; this branch is outside the trusted class.")
            return 0
        print("api-check: failed: this branch changes the public surface, so it is outside the trusted class.")
        return 1
    if release.failed:
        message = (
            f"release precondition only: main holds public-surface changes since {tag} that this "
            "branch does not make; a release cut from this head would ship them."
        )
        if args.gate:
            print(f"api-check: warning: {message}")
            return 0
        print(f"api-check: failed: {message}")
        return 3
    print("api-check: passed: no public surface change against the merge base or the last release tag.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
