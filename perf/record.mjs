// Thin entry point (coverage exclusion: host bootstrap). All logic is in lib/cli.mjs.
import { main } from "./lib/cli.mjs";

process.exitCode = await main(process.argv.slice(2));
