// Thin entry point (coverage exclusion: host bootstrap). All logic is in lib/relevance-cli.mjs.
import { runRelevance } from "../lib/relevance-cli.mjs";

process.exitCode = await runRelevance(process.argv.slice(2));
