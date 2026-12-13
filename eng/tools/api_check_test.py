"""Tests for api_check.py: each builds a throwaway git repository shaped like this one.

Run: python3 -m unittest discover -s eng/tools -p '*_test.py'
"""

from __future__ import annotations

import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

SCRIPT = Path(__file__).resolve().with_name("api_check.py")

PROPS = """<Project>
  <PropertyGroup>
    <HeadlessEnforceConfigureAwait Condition="'$(HeadlessEnforceConfigureAwait)' == ''">false</HeadlessEnforceConfigureAwait>
    <LangVersion Condition="'$(LangVersion)' == ''">latest</LangVersion>
    <_HeadlessPrivate>true</_HeadlessPrivate>
  </PropertyGroup>
  <ItemGroup>
    <HeadlessBannedSymbols Include="a.txt" />
  </ItemGroup>
</Project>
"""

TARGETS = """<Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
  <!-- $(CommentedKnob) -->
  <Target Name="HeadlessScaffoldConfigFiles" BeforeTargets="Build" Condition="'$(DisableSupportScaffold)' != 'true'">
    <PropertyGroup>
      <HeadlessScaffolded>$(HeadlessEnforceConfigureAwait)</HeadlessScaffolded>
    </PropertyGroup>
  </Target>
  <Target Name="_HeadlessInternal" />
</Project>
"""

# Hermetic git: no user or system config, so global hooks, signing, and templates never run.
GIT_ENV = {
    **os.environ,
    "GIT_CONFIG_GLOBAL": os.devnull,
    "GIT_CONFIG_NOSYSTEM": "1",
    "GIT_AUTHOR_NAME": "t",
    "GIT_AUTHOR_EMAIL": "t@example.com",
    "GIT_COMMITTER_NAME": "t",
    "GIT_COMMITTER_EMAIL": "t@example.com",
}


class Repo:
    def __init__(self, root: Path) -> None:
        self.root = root

    def git(self, *args: str) -> str:
        return subprocess.run(
            ["git", *args], cwd=self.root, env=GIT_ENV, check=True, capture_output=True, text=True
        ).stdout

    def write(self, path: str, text: str) -> None:
        file = self.root / path
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_text(text)

    def edit(self, path: str, old: str, new: str) -> None:
        file = self.root / path
        text = file.read_text()
        assert old in text, f"{old!r} not in {path}"
        file.write_text(text.replace(old, new))

    def commit(self, message: str) -> None:
        self.git("add", "-A")
        self.git("commit", "-q", "-m", message)

    def check(self, *args: str) -> subprocess.CompletedProcess[str]:
        return subprocess.run(
            [sys.executable, str(SCRIPT), "--base", "main", *args],
            cwd=self.root,
            env=GIT_ENV,
            capture_output=True,
            text=True,
        )


def add_package(repo: Repo, name: str) -> None:
    repo.write(f"src/{name}/{name}.csproj", "<Project />\n")
    repo.write(f"src/{name}/build/{name}.props", "<Project />\n")


class ApiCheckTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.repo = Repo(Path(self._tmp.name))
        self.repo.git("init", "-q", "-b", "main")
        self.repo.write("src/Headless.NET.Sdk/Headless.NET.Sdk.csproj", "<Project />\n")
        self.repo.write("src/Headless.NET.Sdk/build/SupportGeneral.props", PROPS)
        self.repo.write("src/Headless.NET.Sdk/build/SupportGeneral.targets", TARGETS)
        self.repo.write("src/Headless.NET.Sdk/sdk/Sdk.props", "<Project />\n")
        self.repo.write("src/_shared/Satellite.props", "<Project><PropertyGroup><X>1</X></PropertyGroup></Project>\n")
        self.repo.commit("initial")
        self.repo.git("tag", "0.1.0")
        self.repo.git("switch", "-q", "-c", "feature")

    def tearDown(self) -> None:
        self._tmp.cleanup()

    def assert_failed(self, result: subprocess.CompletedProcess[str], code: int, *expected: str) -> None:
        self.assertEqual(result.returncode, code, result.stdout + result.stderr)
        for text in expected:
            self.assertIn(text, result.stdout)

    def test_should_fail_naming_the_property_when_a_public_property_is_removed(self) -> None:
        line = PROPS.splitlines()[2] + "\n"
        self.repo.edit("src/Headless.NET.Sdk/build/SupportGeneral.props", line, "")
        self.repo.commit("remove")
        result = self.repo.check()
        self.assert_failed(result, 1, "property HeadlessEnforceConfigureAwait removed", "Branch against merge base")
        self.assertNotIn(" added", result.stdout)

    def test_should_fail_naming_the_property_when_a_public_property_is_added(self) -> None:
        self.repo.edit("src/Headless.NET.Sdk/build/SupportGeneral.props", "<_HeadlessPrivate>", "<HeadlessNewKnob>x</HeadlessNewKnob><_HeadlessPrivate>")
        self.repo.commit("add")
        self.assert_failed(self.repo.check(), 1, "property HeadlessNewKnob added")

    def test_should_fail_naming_the_target_and_item_when_they_are_removed(self) -> None:
        self.repo.write("src/Headless.NET.Sdk/build/SupportGeneral.targets", "<Project />\n")
        self.repo.edit("src/Headless.NET.Sdk/build/SupportGeneral.props", '<HeadlessBannedSymbols Include="a.txt" />', "")
        self.repo.commit("remove target and item")
        self.assert_failed(
            self.repo.check(),
            1,
            "target HeadlessScaffoldConfigFiles removed",
            "property HeadlessScaffolded removed",
            "item HeadlessBannedSymbols removed",
        )

    def test_should_fail_naming_the_knob_when_its_only_read_is_removed(self) -> None:
        self.repo.edit("src/Headless.NET.Sdk/build/SupportGeneral.targets", " Condition=\"'$(DisableSupportScaffold)' != 'true'\"", "")
        self.repo.commit("drop opt-out")
        self.assert_failed(self.repo.check(), 1, "property read DisableSupportScaffold removed")

    def test_should_ignore_names_inside_comments(self) -> None:
        self.repo.edit("src/Headless.NET.Sdk/build/SupportGeneral.targets", "<!-- $(CommentedKnob) -->", "")
        self.repo.commit("drop comment")
        self.assertEqual(self.repo.check().returncode, 0)

    def test_should_pass_when_an_existing_name_gains_a_read_or_a_default(self) -> None:
        self.repo.edit(
            "src/Headless.NET.Sdk/build/SupportGeneral.props",
            "<_HeadlessPrivate>",
            "<DisableSupportScaffold Condition=\"'$(DisableSupportScaffold)' == ''\">false</DisableSupportScaffold>"
            "<HeadlessScaffolded Condition=\"'$(HeadlessScaffolded)' == ''\">false</HeadlessScaffolded><_HeadlessPrivate>",
        )
        self.repo.commit("default for a read-only knob, guard on an existing set")
        result = self.repo.check()
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)

    def test_should_pass_when_only_private_names_change(self) -> None:
        self.repo.edit("src/Headless.NET.Sdk/build/SupportGeneral.props", "_HeadlessPrivate", "_HeadlessRenamed")
        self.repo.edit("src/Headless.NET.Sdk/build/SupportGeneral.targets", "_HeadlessInternal", "_HeadlessOther")
        self.repo.commit("private rename")
        result = self.repo.check()
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)

    def test_should_pass_and_say_behavior_is_not_covered_when_only_a_default_changes(self) -> None:
        self.repo.edit("src/Headless.NET.Sdk/build/SupportGeneral.props", ">false</HeadlessEnforceConfigureAwait>", ">true</HeadlessEnforceConfigureAwait>")
        self.repo.commit("default")
        result = self.repo.check()
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertIn("names, not behavior", result.stdout)
        self.assertIn("src/Headless.NET.Sdk/build/SupportGeneral.props", result.stdout)

    def test_should_pass_when_a_name_moves_between_files_of_one_package(self) -> None:
        self.repo.edit("src/Headless.NET.Sdk/build/SupportGeneral.props", "<LangVersion Condition=\"'$(LangVersion)' == ''\">latest</LangVersion>", "")
        self.repo.write("src/Headless.NET.Sdk/sdk/Sdk.props", "<Project><PropertyGroup><LangVersion Condition=\"'$(LangVersion)' == ''\">latest</LangVersion></PropertyGroup></Project>\n")
        self.repo.commit("move")
        result = self.repo.check()
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)

    def test_should_fail_as_a_new_package_when_a_packable_project_is_added(self) -> None:
        add_package(self.repo, "Headless.NET.Sdk.Worker")
        self.repo.commit("new package")
        self.assert_failed(self.repo.check(), 1, "Headless.NET.Sdk.Worker: new package")

    def test_should_fail_as_a_removed_package_when_a_packable_project_is_deleted(self) -> None:
        add_package(self.repo, "Headless.NET.Sdk.Worker")
        self.repo.commit("new package")
        self.repo.git("switch", "-q", "main")
        self.repo.git("merge", "-q", "--ff-only", "feature")
        self.repo.git("tag", "0.2.0")
        self.repo.git("switch", "-q", "-c", "drop")
        self.repo.git("rm", "-q", "-r", "src/Headless.NET.Sdk.Worker")
        self.repo.commit("drop package")
        self.assert_failed(self.repo.check(), 1, "Headless.NET.Sdk.Worker: package removed")

    def test_should_read_every_packed_folder_and_nested_group(self) -> None:
        self.repo.write(
            "src/Headless.NET.Sdk/buildMultiTargeting/Headless.NET.Sdk.targets",
            "<Project><Choose><When Condition=\"'$(TargetFramework)' != ''\"><PropertyGroup><HeadlessInner>1</HeadlessInner></PropertyGroup></When></Choose>"
            "<ItemDefinitionGroup><HeadlessDefinition /></ItemDefinitionGroup></Project>\n",
        )
        self.repo.commit("multi-targeting")
        self.assert_failed(
            self.repo.check(),
            1,
            "property HeadlessInner added (buildMultiTargeting/Headless.NET.Sdk.targets)",
            "item HeadlessDefinition added",
            "property read TargetFramework added",
        )

    def test_should_compare_the_whole_repository_when_run_from_a_subdirectory(self) -> None:
        self.repo.edit("src/Headless.NET.Sdk/build/SupportGeneral.props", "<_HeadlessPrivate>", "<HeadlessNewKnob>x</HeadlessNewKnob><_HeadlessPrivate>")
        self.repo.commit("add")
        result = subprocess.run(
            [sys.executable, str(SCRIPT), "--base", "main"],
            cwd=self.repo.root / "src" / "Headless.NET.Sdk",
            env=GIT_ENV,
            capture_output=True,
            text=True,
        )
        self.assert_failed(result, 1, "property HeadlessNewKnob added")

    def test_should_ignore_folders_outside_the_packed_build_and_sdk_folders(self) -> None:
        self.repo.write("src/_shared/Satellite.props", "<Project />\n")
        self.repo.write("src/Headless.NET.Sdk/configurations/x.props", "<Project><PropertyGroup><Y>1</Y></PropertyGroup></Project>\n")
        self.repo.commit("outside")
        self.assertEqual(self.repo.check().returncode, 0)

    def test_should_count_uncommitted_changes_in_the_working_tree(self) -> None:
        self.repo.edit("src/Headless.NET.Sdk/build/SupportGeneral.props", "<_HeadlessPrivate>", "<HeadlessDirty>x</HeadlessDirty><_HeadlessPrivate>")
        result = self.repo.check()
        self.assert_failed(result, 1, "property HeadlessDirty added", "uncommitted changes")

    def test_should_fail_only_the_release_precondition_when_main_holds_unreleased_changes(self) -> None:
        self.repo.git("switch", "-q", "main")
        self.repo.edit("src/Headless.NET.Sdk/build/SupportGeneral.props", "<HeadlessBannedSymbols", "<HeadlessRenamedSymbols")
        self.repo.commit("unreleased rename on main")
        self.repo.git("switch", "-q", "-c", "fix")
        self.repo.edit("src/Headless.NET.Sdk/build/SupportGeneral.props", ">latest<", ">preview<")
        self.repo.commit("fix")
        result = self.repo.check()
        self.assert_failed(
            result,
            3,
            "Branch against merge base",
            "Release precondition against last release tag 0.1.0: FAIL",
            "item HeadlessBannedSymbols removed",
            "release precondition only",
        )
        self.assertRegex(result.stdout, r"Branch against merge base \w+ with main: pass")

    def test_should_pass_the_gate_but_still_warn_when_only_the_release_precondition_fails(self) -> None:
        self.repo.git("switch", "-q", "main")
        self.repo.edit("src/Headless.NET.Sdk/build/SupportGeneral.props", "<HeadlessBannedSymbols", "<HeadlessRenamedSymbols")
        self.repo.commit("unreleased rename on main")
        self.repo.git("switch", "-q", "-c", "fix")
        result = self.repo.check("--gate")
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertIn("release precondition only", result.stdout)

    def test_should_fail_the_gate_when_the_branch_changes_the_surface(self) -> None:
        self.repo.edit("src/Headless.NET.Sdk/build/SupportGeneral.props", "<_HeadlessPrivate>", "<HeadlessNewKnob>x</HeadlessNewKnob><_HeadlessPrivate>")
        self.repo.commit("add")
        self.assert_failed(self.repo.check("--gate"), 1, "property HeadlessNewKnob added")

    def test_should_pass_the_gate_and_still_report_when_the_change_is_declared_intended(self) -> None:
        self.repo.edit("src/Headless.NET.Sdk/build/SupportGeneral.props", "<_HeadlessPrivate>", "<HeadlessNewKnob>x</HeadlessNewKnob><_HeadlessPrivate>")
        self.repo.commit("add")
        result = self.repo.check("--gate", "--intended")
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertIn("property HeadlessNewKnob added", result.stdout)
        self.assertIn("outside the trusted class", result.stdout)

    def test_should_ignore_intended_outside_the_gate(self) -> None:
        self.repo.edit("src/Headless.NET.Sdk/build/SupportGeneral.props", "<_HeadlessPrivate>", "<HeadlessNewKnob>x</HeadlessNewKnob><_HeadlessPrivate>")
        self.repo.commit("add")
        result = self.repo.check("--intended")
        self.assertEqual(result.returncode, 2, result.stdout + result.stderr)
        self.assertIn("--intended needs --gate", result.stderr)

    def test_should_fail_closed_with_a_fetch_hint_when_no_release_tag_exists(self) -> None:
        self.repo.git("tag", "-d", "0.1.0")
        result = self.repo.check()
        self.assertEqual(result.returncode, 2, result.stdout + result.stderr)
        self.assertIn("git fetch --tags", result.stderr)

    def test_should_ignore_prefixed_tags_as_minver_does(self) -> None:
        self.repo.git("tag", "-d", "0.1.0")
        self.repo.git("tag", "v0.1.0")
        result = self.repo.check()
        self.assertEqual(result.returncode, 2, result.stdout + result.stderr)
        self.assertIn("no release tag", result.stderr)

    def test_should_fail_closed_when_the_base_cannot_be_resolved(self) -> None:
        result = subprocess.run(
            [sys.executable, str(SCRIPT), "--base", "origin/nope"],
            cwd=self.repo.root,
            env=GIT_ENV,
            capture_output=True,
            text=True,
        )
        self.assertEqual(result.returncode, 2, result.stdout + result.stderr)
        self.assertIn("origin/nope", result.stderr)

    def test_should_fail_closed_naming_the_file_when_a_surface_file_is_not_xml(self) -> None:
        self.repo.write("src/Headless.NET.Sdk/build/SupportGeneral.props", "<Project>")
        result = self.repo.check()
        self.assertEqual(result.returncode, 2, result.stdout + result.stderr)
        self.assertIn("src/Headless.NET.Sdk/build/SupportGeneral.props", result.stderr)


if __name__ == "__main__":
    unittest.main()
