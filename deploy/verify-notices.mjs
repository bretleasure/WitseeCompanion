import { readFileSync } from "node:fs";
import { join } from "node:path";

// Check the shipping manifest so build tools and test dependencies stay out of the inventory.
const publishDir = process.argv[2];
const readPublished = name => readFileSync(join(publishDir, name), "utf8");
for (const name of ["LICENSE", "NOTICE", "THIRD-PARTY-NOTICES.txt"]) {
    const original = readFileSync(new URL(`../${name}`, import.meta.url), "utf8");
    if (!original.trim() || readPublished(name) !== original) {
        throw new Error(`The published ${name} must match the repository copy.`);
    }
}

const inventory = new Set(readPublished("THIRD-PARTY-NOTICES.txt").split(/\r?\n/).map(line => line.trim()));
const { libraries } = JSON.parse(readPublished("WitseeCompanion.Web.deps.json"));
for (const [name, library] of Object.entries(libraries)) {
    if (library.type === "package" && !inventory.has(name)) {
        console.error(`Review the license for ${name} and update THIRD-PARTY-NOTICES.txt.`);
        process.exitCode = 1;
    }
}
