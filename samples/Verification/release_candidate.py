"""Verify the source and artifact identities for the manual NuGet release."""

import argparse
from hashlib import sha256
from io import BytesIO
import json
import os
from pathlib import Path
import re
import subprocess
import sys
from urllib.error import HTTPError
from urllib.parse import urlsplit
from urllib.request import HTTPRedirectHandler, Request, build_opener
from xml.etree import ElementTree
from zipfile import ZipFile


REPOSITORY = "Peter537/PdfBuildEngine"
REPOSITORY_URL = "https://github.com/" + REPOSITORY
WORKFLOW = ".github/workflows/release-nuget.yml"
BRANCH = "refs/heads/main"
PACKAGE_ID = "PdfBuildEngine"
VERSION = "0.1.0"
TAG = "v" + VERSION
SDK = "10.0.405"
PACKAGE = f"{PACKAGE_ID}.{VERSION}.nupkg"
ASSEMBLY = f"lib/net10.0/{PACKAGE_ID}.dll"
RECEIPT = "release-receipt.json"
PROJECT = "src/PdfBuildEngine/PdfBuildEngine.csproj"
RELEASE_INPUTS = (WORKFLOW, "samples/Verification/release_candidate.py", "samples/Verification/VerificationHost.ps1")
MAX_ARTIFACT_BYTES = 16 * 1024 * 1024


def require(condition, message):
    if not condition:
        raise ValueError(message)


def digest(data):
    return sha256(data).hexdigest()


def identifier(value, digits, name):
    require(re.fullmatch(rf"[0-9a-f]{{{digits}}}", value), f"Invalid {name}.")
    return value


def positive_integer(value, name):
    require(re.fullmatch(r"[1-9][0-9]{0,18}", value), f"Invalid {name}.")
    return int(value)


def git(*args):
    return subprocess.check_output(["git", *args], text=True, encoding="utf-8").strip()


def check_dispatch(repository, ref, workflow_ref, event):
    require(repository == REPOSITORY and ref == BRANCH and event == "workflow_dispatch"
            and workflow_ref == f"{REPOSITORY}/{WORKFLOW}@{BRANCH}",
            "Release requires manual dispatch of the approved workflow from the intended repository's main branch.")


def check_version(project):
    require([element.text for element in project.findall("./PropertyGroup/Version")] == [VERSION]
            and [element.text for element in project.findall("./PropertyGroup/PackageId")] == [PACKAGE_ID],
            "The project identity or version differs from the release tag.")


def check_source(commit, workflow_sha, *, git_read=git):
    require(git_read("rev-parse", "--verify", f"refs/tags/{TAG}^{{commit}}") == commit,
            "The release tag does not identify the approved commit.")
    require(git_read("merge-base", commit, "refs/remotes/origin/main") == commit,
            "The approved commit is outside origin/main.")
    require(not git_read("diff", "--name-only", workflow_sha, commit, "--", *RELEASE_INPUTS),
            "The dispatch workflow or validator differs from the approved source.")


def current_dispatch():
    check_dispatch(os.environ["GITHUB_REPOSITORY"], os.environ["GITHUB_REF"],
                   os.environ["GITHUB_WORKFLOW_REF"], os.environ["GITHUB_EVENT_NAME"])
    commit = identifier(os.environ["APPROVED_COMMIT"], 40, "approved source SHA")
    workflow_sha = identifier(os.environ["GITHUB_WORKFLOW_SHA"], 40, "dispatch workflow SHA")
    return commit, workflow_sha


def read_package(payload, commit):
    with ZipFile(BytesIO(payload)) as archive:
        entries = archive.infolist()
        require(len({item.filename for item in entries}) == len(entries), "Duplicate package entries.")
        require(sum(entry.file_size for entry in entries) <= MAX_ARTIFACT_BYTES, "The package is too large.")
        metadata = ElementTree.fromstring(archive.read(f"{PACKAGE_ID}.nuspec")).find("{*}metadata")
        require(metadata is not None and metadata.findtext("{*}id") == PACKAGE_ID
                and metadata.findtext("{*}version") == VERSION, "The package identity differs from the release tag.")
        repository = metadata.findall("{*}repository")
        require(len(repository) == 1 and repository[0].attrib == {
            "type": "git", "url": REPOSITORY_URL, "commit": commit,
        }, "The nuspec repository and commit differ from the approved provenance.")
        require(not metadata.findall(".//{*}dependency"), "The package has runtime dependencies.")
        members = {entry.filename: digest(archive.read(entry)) for entry in entries}
        return members[ASSEMBLY], members


def run_identity(commit, workflow_sha, run_id, attempt):
    return {
        "mode": "dry-run", "repository": REPOSITORY, "ref": BRANCH,
        "workflowRef": f"{REPOSITORY}/{WORKFLOW}@{BRANCH}", "workflowSha": workflow_sha,
        "sourceCommit": commit, "tag": TAG, "packageId": PACKAGE_ID, "version": VERSION,
        "sdk": SDK, "configuration": "Release", "lockedRestore": True, "runId": run_id, "attempt": attempt,
    }


def package_record(payload, commit):
    library, entries = read_package(payload, commit)
    return {"packageSha256": digest(payload), "assemblySha256": library, "packageMembers": entries}


def check_consumer(consumer, commit, record):
    consumer_identity = (consumer["packageMode"], consumer["sourceCommit"], consumer["repositoryUrl"],
                         consumer["packageSha256"], consumer["restoredPackageSha256"],
                         consumer["loadedLibrarySha256"])
    require(consumer_identity == ("candidate", commit, REPOSITORY_URL,
                                  record["packageSha256"], record["packageSha256"], record["assemblySha256"]),
            "The isolated consumer tested different package bytes or provenance.")


def write_receipt(output, consumer_path):
    commit, workflow_sha = current_dispatch()
    run_id = positive_integer(os.environ["GITHUB_RUN_ID"], "run ID")
    attempt = positive_integer(os.environ["GITHUB_RUN_ATTEMPT"], "attempt")
    payload = (output / PACKAGE).read_bytes()
    record = package_record(payload, commit)
    consumer = json.loads(consumer_path.read_bytes())
    check_consumer(consumer, commit, record)
    receipt = {**run_identity(commit, workflow_sha, run_id, attempt), **record,
               "consumer": consumer, "runnerImage": os.environ.get("ImageOS", os.environ["RUNNER_OS"]),
               "runnerArchitecture": os.environ["RUNNER_ARCH"]}
    (output / RECEIPT).write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")


def bundle_name(run_id, attempt):
    return f"pdfbuildengine-{VERSION}-run-{run_id}-attempt-{attempt}"


def check_run(run, artifact, run_id, attempt, artifact_id, archive_sha):
    require(run["id"] == run_id and run["run_attempt"] == attempt and run["event"] == "workflow_dispatch"
            and run["status"] == "completed" and run["conclusion"] == "success"
            and run["path"] in (WORKFLOW, f"{WORKFLOW}@main") and run["head_branch"] == "main"
            and run["repository"]["full_name"] == run["head_repository"]["full_name"] == REPOSITORY,
            "The selected run attempt is not a successful manual run of the intended release workflow on main.")
    record = artifact["workflow_run"]
    require(artifact["id"] == artifact_id and artifact["name"] == bundle_name(run_id, attempt)
            and artifact["expired"] is False and artifact["digest"] == "sha256:" + archive_sha
            and record["id"] == run_id and record["head_sha"] == run["head_sha"]
            and record["repository_id"] == run["repository"]["id"] == record["head_repository_id"]
            and record["head_branch"] == "main",
            "The artifact does not belong to the approved run and attempt or has a different archive digest.")
    return identifier(run["head_sha"], 40, "dry-run workflow SHA")


def check_bundle(archive, archive_sha, package_sha, expected):
    require(digest(archive) == archive_sha, "The downloaded artifact archive SHA-256 differs.")
    with ZipFile(BytesIO(archive)) as bundle:
        require(sorted(bundle.namelist()) == sorted((PACKAGE, RECEIPT)),
                "The artifact must contain exactly the candidate package and its release receipt.")
        require(sum(entry.file_size for entry in bundle.infolist()) <= MAX_ARTIFACT_BYTES,
                "The artifact contents are too large.")
        payload = bundle.read(PACKAGE)
        receipt = json.loads(bundle.read(RECEIPT))
    require(digest(payload) == package_sha, "The artifact's package SHA-256 differs from release clearance.")
    require(all(receipt.get(key) == value for key, value in expected.items()),
            "The artifact receipt differs from the approved dry-run identity.")
    record = package_record(payload, expected["sourceCommit"])
    require(all(receipt.get(key) == value for key, value in record.items()),
            "The artifact contents differ from the dry-run receipt.")
    check_consumer(receipt["consumer"], expected["sourceCommit"], record)
    return payload


class HttpsRedirect(HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        require(urlsplit(newurl).scheme == "https", "Unexpected non-HTTPS download redirect.")
        return super().redirect_request(req, fp, code, msg, headers, newurl)


def get(url, token=None):
    request = Request(url, headers={"User-Agent": "PdfBuildEngine-release", "Accept": "application/vnd.github+json"})
    if token:
        request.add_unredirected_header("Authorization", "Bearer " + token)
    with build_opener(HttpsRedirect).open(request, timeout=60) as response:
        data = response.read(MAX_ARTIFACT_BYTES + 1)
    require(len(data) <= MAX_ARTIFACT_BYTES, "The response exceeds the release artifact limit.")
    return data


def github(resource):
    return get(f"https://api.github.com/repos/{REPOSITORY}{resource}", os.environ["GH_TOKEN"])


def verify_publish(output):
    commit, workflow_sha = current_dispatch()
    require(git("rev-parse", "HEAD") == workflow_sha, "The publish checkout differs from the dispatch workflow SHA.")
    check_source(commit, workflow_sha)
    run_id = positive_integer(os.environ["DRY_RUN_ID"], "dry-run ID")
    attempt = positive_integer(os.environ["DRY_RUN_ATTEMPT"], "dry-run attempt")
    artifact_id = positive_integer(os.environ["ARTIFACT_ID"], "artifact ID")
    archive_sha = identifier(os.environ["ARTIFACT_SHA256"], 64, "approved artifact archive SHA-256")
    package_sha = identifier(os.environ["PACKAGE_SHA256"], 64, "approved package SHA-256")
    run = json.loads(github(f"/actions/runs/{run_id}/attempts/{attempt}"))
    artifact = json.loads(github(f"/actions/artifacts/{artifact_id}"))
    dry_workflow_sha = check_run(run, artifact, run_id, attempt, artifact_id, archive_sha)
    check_source(commit, dry_workflow_sha)
    expected = run_identity(commit, dry_workflow_sha, run_id, attempt)
    archive = github(f"/actions/artifacts/{artifact_id}/zip")
    payload = check_bundle(archive, archive_sha, package_sha, expected)
    try:
        get(f"https://api.nuget.org/v3-flatcontainer/{PACKAGE_ID.lower()}/{VERSION}/{PACKAGE_ID.lower()}.nuspec")
    except HTTPError as error:
        if error.code != 404:
            raise
    else:
        raise ValueError("This package version already exists on NuGet.org.")
    with output.open("xb") as file:
        file.write(payload)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=("checkout", "receipt", "private-repository", "verify-publish"))
    parser.add_argument("output", type=Path, nargs="?")
    parser.add_argument("--consumer", type=Path)
    args = parser.parse_args()
    if args.action == "checkout":
        commit, workflow_sha = current_dispatch()
        require(git("rev-parse", "HEAD") == workflow_sha, "The checkout differs from the dispatch workflow SHA.")
        check_source(commit, workflow_sha)
        git("switch", "--detach", commit)
        require(git("rev-parse", "HEAD") == commit and not git("status", "--porcelain", "--untracked-files=all"),
                "The candidate checkout is not clean or differs from the approved commit.")
        check_version(ElementTree.parse(PROJECT).getroot())
    elif args.action == "receipt":
        write_receipt(args.output, args.consumer)
    elif args.action == "private-repository":
        require(json.loads(github(""))["private"] is True,
                "Keep the repository private through the exact hosted artifact audit.")
    else:
        verify_publish(args.output)


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, KeyError, subprocess.CalledProcessError) as error:
        # HTTP errors can include the signed CDN URL. Keep that URL out of the workflow logs.
        sys.exit(f"Release validation failed (HTTP {error.code})." if isinstance(error, HTTPError) else str(error))
