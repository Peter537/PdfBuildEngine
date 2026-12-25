"""Rasterize one local verification page and decode the rasterizer's PNG."""

from io import BytesIO
import subprocess

from PIL import Image


def raster_png(path, page, rasterizer, *, dpi=72):
    if path.anchor.startswith("\\\\"):
        raise ValueError("The PDF raster proof requires a local file.")
    source = path.resolve(strict=True)
    if source.anchor.startswith("\\\\") or not source.is_file():
        raise ValueError("The PDF raster proof requires a local file.")
    number = str(page)
    result = subprocess.run(
        [rasterizer, "-r", str(dpi), "-f", number, "-l", number, "-png", str(source)],
        check=True, capture_output=True,
    )
    with Image.open(BytesIO(result.stdout), formats=("PNG",)) as image:
        return image.convert("RGB")
