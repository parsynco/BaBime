import { copyFile, cp, mkdir, readdir } from "node:fs/promises";
import { existsSync } from "node:fs";
import { createRequire } from "node:module";
import path from "node:path";
import { fileURLToPath } from "node:url";

const scriptsDir = path.dirname(fileURLToPath(import.meta.url));
const webRoot = path.resolve(scriptsDir, "..");
const repoRoot = path.resolve(webRoot, "..");
const wwwroot = path.join(repoRoot, "src", "Babimeh.Web", "wwwroot");

async function copyTokens() {
  await mkdir(path.join(wwwroot, "css"), { recursive: true });
  await copyFile(
    path.join(webRoot, "shared-ui", "tokens.css"),
    path.join(wwwroot, "css", "tokens.css"),
  );
  console.log("tokens.css -> wwwroot/css");
}

async function copyFontAwesome() {
  const require = createRequire(import.meta.url);
  const packageJson = require.resolve("@fortawesome/fontawesome-free/package.json");
  const packageRoot = path.dirname(packageJson);

  const target = path.join(wwwroot, "lib", "fontawesome");
  await mkdir(path.join(target, "css"), { recursive: true });
  await cp(path.join(packageRoot, "webfonts"), path.join(target, "webfonts"), {
    recursive: true,
  });
  await copyFile(
    path.join(packageRoot, "css", "all.min.css"),
    path.join(target, "css", "all.min.css"),
  );
  console.log("FontAwesome 6 -> wwwroot/lib/fontawesome");
}

async function copyDanaFonts() {
  const source = path.join(webRoot, "shared-ui", "fonts", "dana");
  const target = path.join(wwwroot, "fonts", "dana");
  await mkdir(target, { recursive: true });

  if (!existsSync(source)) {
    return;
  }

  const files = await readdir(source);
  const fontFiles = files.filter((file) => /\.(woff2?|ttf|otf)$/i.test(file));

  if (fontFiles.length === 0) {
    console.warn(
      "Dana fonts not found. Add licensed woff2 files to web/shared-ui/fonts/dana/ (see its README).",
    );
    return;
  }

  await Promise.all(
    fontFiles.map((file) => copyFile(path.join(source, file), path.join(target, file))),
  );
  console.log(`Dana fonts -> wwwroot/fonts/dana (${fontFiles.length} files)`);
}

await copyTokens();
await copyFontAwesome();
await copyDanaFonts();
