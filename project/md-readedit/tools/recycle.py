"""Eigene gewöhnliche Arbeitsdateien über den Windows-Papierkorb bereinigen."""
from pathlib import Path
import os
import shutil
import subprocess


def recycle(path: Path, root: Path) -> None:
    path, root = Path(path).absolute(), Path(root).resolve()
    if not path.exists():
        return
    if path == root or not path.resolve().is_relative_to(root):
        raise ValueError("Bereinigungsziel liegt außerhalb des bestätigten Arbeitsbereichs.")
    for item in (path, *path.parents):
        if item.is_symlink() or (hasattr(item, "is_junction") and item.is_junction()):
            raise ValueError("Verknüpfungen sind keine Bereinigungsziele.")
        if item == root:
            break
    if os.environ.get("GITHUB_ACTIONS") == "true" and os.environ.get("RUNNER_ENVIRONMENT") == "github-hosted":
        shutil.rmtree(path) if path.is_dir() else path.unlink()
        return
    if os.name != "nt":
        raise RuntimeError("Ein Windows-Papierkorb ist für diese lokale Bereinigung erforderlich.")
    environment = dict(os.environ, MDREADEDIT_RECYCLE_PATH=str(path), MDREADEDIT_RECYCLE_KIND="directory" if path.is_dir() else "file")
    subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-Command",
        "$ErrorActionPreference='Stop'; Add-Type -AssemblyName Microsoft.VisualBasic; "
        "if ($env:MDREADEDIT_RECYCLE_KIND -eq 'directory') { "
        "[Microsoft.VisualBasic.FileIO.FileSystem]::DeleteDirectory($env:MDREADEDIT_RECYCLE_PATH,'OnlyErrorDialogs','SendToRecycleBin') "
        "} else { [Microsoft.VisualBasic.FileIO.FileSystem]::DeleteFile($env:MDREADEDIT_RECYCLE_PATH,'OnlyErrorDialogs','SendToRecycleBin') }"],
        env=environment, check=True, capture_output=True)
