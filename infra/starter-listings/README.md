# Starter listings: reading the map

ST-083, design [§9.2](../../Docs/design/ST-083-starter-listings.md). By hand, when we choose to. Nobody sees what it stores while the switch
is off, and the command that turns it on comes with slice 2.

The map file holds phone numbers and names of people. **Keep it out of the repository** (`.gitignore` refuses it under the name used here), on a
disk that isn't shared, and delete it after the run together with the file of names beside it.

1. **Download.** [places.overpassql](places.overpassql) asks OpenStreetMap's Overpass server for the named places in the box around Bengaluru,
   about 15 MB:

   ```sh
   curl --fail --data-urlencode data@infra/starter-listings/places.overpassql \
     https://overpass-api.de/api/interpreter -o <private folder>/places.json
   ```

   A busy server answers with an error, or with a file that carries a `remark`, which the command refuses: try again later.
2. **Look.** In the worker's image, or its build folder, with the settings the worker has:

   ```sh
   dotnet ItsNearby.Worker.dll starter-listings read <private folder>/places.json
   ```

   It stores nothing. It prints counts by rule, the file's SHA-256 and the ids staff must look at, and writes the new and changed names to
   `places.json.names.txt`. Read that file: a name that shouldn't be shown is a word or a kind to add to the rules, with a new version.
3. **Store that very file:** the same command with `--confirm <SHA-256>`. Started again after a stop, it goes on.
4. **Delete** both files.

It ends with 0 when it's done, 1 when it refused (it says why), 2 for a wrong command line and 130 when it was stopped.

**Keys.** From slice 3 on, a listing that staff removed leaves hashes under a key of their own,
`Provider__StarterListings__RemovalKeys__<version>` (32 random bytes in base64, from the secret store). Keep every version that a stored removal
names: without its key `read` refuses, as removed shops would come back unnoticed. Until then no key is needed.

The data is © OpenStreetMap contributors, under the [ODbL](https://www.openstreetmap.org/copyright).
