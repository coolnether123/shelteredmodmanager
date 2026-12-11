"""Compile the C# fences in the modder docs and check local Markdown links."""
import argparse
import re
import subprocess
from pathlib import Path
from tempfile import TemporaryDirectory
from urllib.parse import unquote, urlsplit

ROOT = Path(__file__).resolve().parents[1]
FENCE = re.compile(r"^ {0,3}`{3,}([^\n]*)\n(.*?)^ {0,3}`{3,}[ \t]*$", re.M | re.S)
LINK = re.compile(r"\]\((<[^>]+>|[^\s)]+)(?:\s+\"[^\"]*\")?\)")
PROGRAM_FILES = Path(r"C:\Program Files")
MSBUILD_BIN = PROGRAM_FILES / "Microsoft Visual Studio/2022/Community/MSBuild/Current/Bin"
FRAMEWORK = Path(r"C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework")


def read(file):
    return file.read_text(encoding="utf-8-sig")


def check_known_issues(file):
    body = read(file)
    current = ("personal API key", "Four Person Expeditions", "enum defined in a helper DLL")
    resolved = ("no time limit", "truncated DLL as compatible",
                "interrupted replacement can leave the mod disabled",
                "removed API type only in a patch attribute")
    errors = [f"missing current issue: {issue}" for issue in current if issue not in body]
    errors.extend(f"still lists a resolved issue: {issue}" for issue in resolved if issue in body)
    print(f"2.0.0 Known Issues, {len(errors)} content failures")
    for error in errors:
        print(error)
    return not errors


def check_links(files):
    errors, external = [], set()
    count = 0
    for file in files:
        body = FENCE.sub("", read(file))
        for match in LINK.finditer(body):
            count += 1
            href = match[1].strip("<>")
            url = urlsplit(href)
            if url.scheme or url.netloc:
                external.add(href)
                continue
            target = file.parent / unquote(url.path) if url.path else file
            if not target.exists():
                errors.append(f"{file.relative_to(ROOT)}: missing {href}")
            elif url.fragment and target.suffix.lower() == ".md":
                used = set()
                for heading in re.findall(r"^#{1,6} +(.+)$", FENCE.sub("", read(target)), re.M):
                    slug = re.sub(r"[^\w\- ]", "", heading.lower()).replace(" ", "-")
                    anchor, index = slug, 1
                    while anchor in used:
                        anchor = f"{slug}-{index}"
                        index += 1
                    used.add(anchor)
                if unquote(url.fragment) not in used:
                    errors.append(f"{file.relative_to(ROOT)}: missing anchor {href}")
    print(f"{count} Markdown links, {len(errors)} broken local targets")
    for error in errors:
        print(error)
    if external:
        print("External destinations (check separately):")
        print("\n".join(sorted(external)))
    return not errors


def run(command, log):
    result = subprocess.run(command, cwd=log.parent, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    log.write_bytes(result.stdout)
    if result.returncode:
        print(f"Exit {result.returncode}: {log}")
        for line in result.stdout.decode(errors="replace").splitlines():
            if "error" in line.lower():
                print(line)
    return result.returncode == 0


def compile_samples(files, args):
    quickstart = ROOT / "documentation/Quickstart.md"
    projects = {kind.strip(): body for kind, body in FENCE.findall(read(quickstart))}
    references = [
        FRAMEWORK / "v3.5/System.Core.dll",
        FRAMEWORK / "v3.0/WindowsBase.dll",
        Path(r"C:\Windows\Microsoft.NET\Framework\v2.0.50727/mscorlib.dll"),
        Path(r"C:\Windows\Microsoft.NET\Framework\v2.0.50727/System.dll"),
        args.game_root / "SMM/ModAPI.dll",
        args.game_root / "SMM/bin/ShelteredAPI.dll",
        args.game_root / "SMM/bin/0Harmony.dll",
        args.managed / "Assembly-CSharp.dll",
        args.managed / "Assembly-CSharp-firstpass.dll",
        args.managed / "UnityEngine.dll",
    ]
    unity_ui = args.managed / "UnityEngine.UI.dll"
    if unity_ui.is_file():
        references.append(unity_ui)
    for path in references:
        if not path.is_file():
            raise FileNotFoundError(path)
    args.logs.mkdir(parents=True, exist_ok=True)
    with TemporaryDirectory(dir=args.logs) as scratch:
        work = Path(scratch)
        sources = []
        for file in files:
            if file == quickstart:
                continue
            body = read(file)
            for match in FENCE.finditer(body):
                if match[1].strip().lower() not in ("csharp", "cs", "c#"):
                    continue
                line = body.count("\n", 0, match.start(2)) + 1
                source = work / f"DocSample{len(sources)}.cs"
                source.write_text(
                    f"namespace {source.stem} {{\n#line {line} \"{file}\"\n{match[2]}\n#line default\n}}\n",
                    encoding="utf-8",
                )
                sources.append(source)
        diagnostics = args.logs / "doc-samples.log"
        options = work / "samples.rsp"
        options.write_text("\n".join([
            "/nologo", "/nostdlib+", "/target:library", f'/out:"{work / "DocSamples.dll"}"',
            *(f'/reference:"{path}"' for path in references),
            *(f'"{source}"' for source in sources),
        ]), encoding="utf-8")
        compiled = run([str(args.msbuild.parent / "Roslyn/csc.exe"), "/noconfig", f"@{options}"], diagnostics)

        project = work / "PlannerVisits.csproj"
        project.write_text(projects["xml"], encoding="utf-8")
        (work / "PlannerVisits.cs").write_text(projects["csharp"], encoding="utf-8")
        quickstart_ok = run([
            str(args.msbuild), str(project), f"/p:GameRoot={args.game_root}",
            f"/p:ManagedDir={args.managed}", "/nologo", "/v:quiet", "/clp:ErrorsOnly",
        ], args.logs / "quickstart.log")
    print(f"{len(sources)} guide samples {'compiled' if compiled else 'failed compilation'}")
    print(f"Quickstart project {'built' if quickstart_ok else 'failed to build'}")
    return compiled and quickstart_ok


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--links-only", action="store_true")
    parser.add_argument("--msbuild", type=Path, default=MSBUILD_BIN / "MSBuild.exe")
    parser.add_argument("--game-root", type=Path, default=ROOT / "Dist")
    parser.add_argument("--managed", type=Path)
    parser.add_argument("--logs", type=Path, default=ROOT / "artifacts/doc-checks")
    args = parser.parse_args()
    files = [ROOT / "readme.md", *sorted((ROOT / "documentation").rglob("*.md"))]
    links_ok = check_links(files)
    issues_ok = check_known_issues(ROOT / "documentation/Known_Issues.md")
    if args.links_only:
        return 0 if links_ok and issues_ok else 1
    if args.managed is None:
        parser.error("--managed is required for C# compilation")
    args.msbuild = args.msbuild.resolve()
    args.game_root = args.game_root.resolve()
    args.managed = args.managed.resolve()
    args.logs = args.logs.resolve()
    samples_ok = compile_samples(files, args)
    return 0 if samples_ok and links_ok and issues_ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
