"""Calibrate the release validator with isolated, single-fault inputs."""

from copy import deepcopy
from io import BytesIO
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch
from urllib.error import HTTPError
from xml.etree import ElementTree
from zipfile import ZipFile

import release_candidate as release


COMMIT = "1" * 40
WORKFLOW_SHA = "2" * 40
RUN, ATTEMPT, ARTIFACT = 10, 2, 23


def zip_bytes(files):
    buffer = BytesIO()
    with ZipFile(buffer, "w") as archive:
        for path, data in files.items():
            archive.writestr(path, data)
    return buffer.getvalue()


def package(repository):
    metadata = f"""<package><metadata>
        <id>{release.PACKAGE_ID}</id><version>{release.VERSION}</version>
        {repository}
    </metadata></package>"""
    return zip_bytes({f"{release.PACKAGE_ID}.nuspec": metadata, release.ASSEMBLY: b"mock assembly"})


class ReleaseCandidateTests(unittest.TestCase):
    def setUp(self):
        self.repository = f'<repository type="git" url="{release.REPOSITORY_URL}" commit="{COMMIT}"/>'
        self.payload = package(self.repository)
        self.package_sha = release.digest(self.payload)
        self.expected = release.run_identity(COMMIT, WORKFLOW_SHA, RUN, ATTEMPT)
        self.receipt = {**self.expected, **release.package_record(self.payload, COMMIT)}
        self.receipt["consumer"] = {
            "packageMode": "candidate", "sourceCommit": COMMIT, "repositoryUrl": release.REPOSITORY_URL,
            "packageSha256": self.package_sha, "restoredPackageSha256": self.package_sha,
            "loadedLibrarySha256": self.receipt["assemblySha256"],
        }
        self.archive = self.bundle(self.payload, self.receipt)
        self.archive_sha = release.digest(self.archive)

    @staticmethod
    def bundle(payload, receipt):
        return zip_bytes({release.PACKAGE: payload, release.RECEIPT: json.dumps(receipt)})

    def test_only_manual_main_dispatch_of_this_workflow(self):
        args = (release.REPOSITORY, release.BRANCH, self.expected["workflowRef"], "workflow_dispatch")
        release.check_dispatch(*args)
        for index, value in enumerate(("fork/PdfBuildEngine", "refs/heads/topic", "another.yml", "push")):
            with self.subTest(value=value), self.assertRaisesRegex(ValueError, "manual dispatch"):
                altered = list(args)
                altered[index] = value
                release.check_dispatch(*altered)

    def test_tag_origin_main_and_workflow_bind_to_approved_source(self):
        output = {"rev-parse": COMMIT, "merge-base": COMMIT, "diff": ""}
        read = lambda action, *_: output[action]
        release.check_source(COMMIT, WORKFLOW_SHA, git_read=read)
        for action, invalid, error in [
            ("rev-parse", WORKFLOW_SHA, "release tag"),
            ("merge-base", WORKFLOW_SHA, "outside origin/main"),
            ("diff", release.WORKFLOW, "differs from the approved source"),
        ]:
            with self.subTest(action=action), self.assertRaisesRegex(ValueError, error):
                normal = output[action]
                try:
                    output[action] = invalid
                    release.check_source(COMMIT, WORKFLOW_SHA, git_read=read)
                finally:
                    output[action] = normal

    def test_version_must_match_tag(self):
        xml = f"<Project><PropertyGroup><PackageId>{release.PACKAGE_ID}</PackageId><Version>{{}}</Version></PropertyGroup></Project>"
        release.check_version(ElementTree.fromstring(xml.format(release.VERSION)))
        with self.assertRaisesRegex(ValueError, "version"):
            release.check_version(ElementTree.fromstring(xml.format("0.1.1")))

    def test_package_provenance_fields_fail_independently(self):
        self.assertEqual(release.read_package(self.payload, COMMIT)[0], release.digest(b"mock assembly"))
        for repository in ("", self.repository.replace(COMMIT, WORKFLOW_SHA),
                           self.repository.replace(release.REPOSITORY_URL, "https://github.com/wrong/repo")):
            with self.subTest(repository=repository), self.assertRaisesRegex(ValueError, "nuspec repository"):
                release.read_package(package(repository), COMMIT)

    def hosted_records(self):
        repository = {"full_name": release.REPOSITORY, "id": 19}
        run = {"id": RUN, "run_attempt": ATTEMPT, "path": f"{release.WORKFLOW}@main", "head_branch": "main",
               "event": "workflow_dispatch", "status": "completed", "conclusion": "success",
               "repository": repository, "head_repository": repository, "head_sha": WORKFLOW_SHA}
        artifact = {"id": ARTIFACT, "name": release.bundle_name(RUN, ATTEMPT), "expired": False,
                    "digest": "sha256:" + self.archive_sha,
                    "workflow_run": {"id": RUN, "head_sha": WORKFLOW_SHA, "head_branch": "main",
                                     "repository_id": 19, "head_repository_id": 19}}
        return run, artifact

    def test_wrong_run_attempt_and_artifact_association(self):
        run, artifact = self.hosted_records()
        args = (RUN, ATTEMPT, ARTIFACT, self.archive_sha)
        self.assertEqual(release.check_run(run, artifact, *args), WORKFLOW_SHA)
        self.assertEqual(release.check_run({**run, "path": release.WORKFLOW}, artifact, *args), WORKFLOW_SHA)
        for key, value in (("id", 99), ("run_attempt", 1), ("conclusion", "failure"),
                           ("path", "another.yml@main"), ("path", f"{release.WORKFLOW}@topic")):
            with self.subTest(key=key), self.assertRaisesRegex(ValueError, "run attempt"):
                release.check_run({**run, key: value}, artifact, *args)
        for key, value in (("id", 99), ("name", release.bundle_name(RUN, ATTEMPT + 1)),
                           ("digest", "sha256:" + "a" * 64), ("expired", True)):
            with self.subTest(key=key), self.assertRaisesRegex(ValueError, "artifact"):
                release.check_run(run, {**artifact, key: value}, *args)
        altered = deepcopy(artifact)
        altered["workflow_run"]["id"] = 99
        with self.assertRaisesRegex(ValueError, "artifact"):
            release.check_run(run, altered, *args)

    def test_exact_bytes_and_dry_run_receipt(self):
        args = (self.archive, self.archive_sha, self.package_sha, self.expected)
        self.assertEqual(release.check_bundle(*args), self.payload)
        with self.assertRaisesRegex(ValueError, "archive SHA-256"):
            release.check_bundle(self.archive, "a" * 64, self.package_sha, self.expected)
        with self.assertRaisesRegex(ValueError, "package SHA-256"):
            release.check_bundle(self.archive, self.archive_sha, "a" * 64, self.expected)
        for key, invalid in (("mode", "publish"), ("sourceCommit", WORKFLOW_SHA), ("attempt", 1)):
            with self.subTest(key=key), self.assertRaisesRegex(ValueError, "artifact receipt"):
                altered = self.bundle(self.payload, {**self.receipt, key: invalid})
                release.check_bundle(altered, release.digest(altered), self.package_sha, self.expected)
        altered = self.bundle(self.payload, {**self.receipt, "assemblySha256": "a" * 64})
        with self.assertRaisesRegex(ValueError, "artifact contents"):
            release.check_bundle(altered, release.digest(altered), self.package_sha, self.expected)
        receipt = deepcopy(self.receipt)
        receipt["consumer"]["restoredPackageSha256"] = "a" * 64
        altered = self.bundle(self.payload, receipt)
        with self.assertRaisesRegex(ValueError, "isolated consumer"):
            release.check_bundle(altered, release.digest(altered), self.package_sha, self.expected)

    def test_publish_preflight_only_writes_verified_bytes(self):
        run, artifact = self.hosted_records()
        responses = {
            f"/actions/runs/{RUN}/attempts/{ATTEMPT}": json.dumps(run).encode(),
            f"/actions/artifacts/{ARTIFACT}": json.dumps(artifact).encode(),
            f"/actions/artifacts/{ARTIFACT}/zip": self.archive,
        }
        inputs = {
            "DRY_RUN_ID": str(RUN), "DRY_RUN_ATTEMPT": str(ATTEMPT), "ARTIFACT_ID": str(ARTIFACT),
            "ARTIFACT_SHA256": self.archive_sha, "PACKAGE_SHA256": self.package_sha,
        }
        unavailable = HTTPError("https://api.nuget.org", 404, "Package version is absent", {}, None)
        with (TemporaryDirectory() as root,
              patch.object(release, "current_dispatch", return_value=(COMMIT, WORKFLOW_SHA)),
              patch.object(release, "git", return_value=WORKFLOW_SHA),
              patch.object(release, "check_source") as source,
              patch.object(release, "github", side_effect=responses.__getitem__) as github,
              patch.object(release, "get", side_effect=unavailable) as nuget,
              patch.dict(release.os.environ, inputs)):
            output = Path(root) / release.PACKAGE
            with patch.dict(release.os.environ, {"PACKAGE_SHA256": "a" * 64}):
                with self.assertRaisesRegex(ValueError, "package SHA-256"):
                    release.verify_publish(output)
            self.assertFalse(output.exists())
            nuget.assert_not_called()
            github.reset_mock()
            source.reset_mock()
            release.verify_publish(output)
            self.assertEqual(output.read_bytes(), self.payload)
            self.assertEqual([call.args[0] for call in github.call_args_list], list(responses))
            self.assertEqual([call.args for call in source.call_args_list], [(COMMIT, WORKFLOW_SHA)] * 2)
            nuget.assert_called_once()


if __name__ == "__main__":
    unittest.main()
