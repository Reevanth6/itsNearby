// Thin entry point (coverage exclusion: host bootstrap). All logic is in lib/steady-rates-cli.mjs.
import { main } from "./lib/steady-rates-cli.mjs";

process.exitCode = await main(process.argv.slice(2));
