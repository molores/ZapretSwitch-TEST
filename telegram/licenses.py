"""Writes the license texts of Python and of the packages bundled with the Telegram helper into one file."""
import pathlib
import re
import sys
from importlib.metadata import distribution

here = pathlib.Path(__file__).parent
bundled = here.joinpath("requirements.txt").read_text().split("# Build only")[0]
parts = [("Python", pathlib.Path(sys.base_prefix, "LICENSE.txt").read_text(encoding="utf-8"))]
for name in re.findall(r"^([\w-]+)==", bundled, re.M):
    d = distribution(name)
    texts = [f.locate().read_text(encoding="utf-8") for f in d.files or [] if re.match(r"(LICEN[CS]E|COPYING|NOTICE)", f.name, re.I)]
    if not texts:
        sys.exit(f"no license text found for {name}")
    parts.append((f"{name} {d.version}", "\n\n".join(texts)))
line = "=" * 78
pathlib.Path(sys.argv[1]).write_text("\n\n".join(f"{line}\n{n}\n{line}\n\n{t.strip()}" for n, t in parts) + "\n", encoding="utf-8")
