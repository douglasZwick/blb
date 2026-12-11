# Creating a File Data Version

When a BLB update changes the serialized file data, add a new versioned data
format instead of changing the shape of an existing version. Existing files
must continue to be read using the format they were written with.

## 1. Preserve the current format

Rename the namespace in the current `FileV#_#Data.cs` file from
`NewestFileData` to its explicit version namespace, such as `FileV1_3Data`.
Keep that file's data classes, binary readers, and binary writers compatible
with the format they already represent. Update older converters' namespace
aliases or references so they point to this explicit version namespace.

## 2. Create the new current format

Copy the former newest data file to a new `FileV#_#Data.cs` file and update
its namespace to `NewestFileData`. This lets the rest of the application
continue using the `NewestFileData` namespace for the current format.

Make the required data model changes in the new file. Update the corresponding
binary readers and writers to read and write the new fields in the same order.
Keep the old version's readers and writers unchanged so older files can still
be parsed.

## 3. Add a conversion from the previous newest format

In the previous newest version's `FileInfo` class, implement both methods from
`FileInfoInterface`:

- `ConvertToNextVersion()` creates a `NewestFileData.FileInfo` and copies or
  transforms every required field from the old version to the new one.
- `ConvertToNewest()` converts to the next version and returns that result's
  `ConvertToNewest()`. This allows older formats to follow the conversion
  chain as additional versions are added.

The current newest format's `ConvertToNewest()` and
`ConvertToNextVersion()` should return `this`. For an example of a previous
version converting its data, see
[`FileV1_2Data.cs`](../Assets/Scripts/FileSystem/FileV1_2Data.cs); the current
format is in
[`FileV1_3Data.cs`](../Assets/Scripts/FileSystem/FileV1_3Data.cs).

## 4. Route older files through their version readers

Update the new format's read path to detect files older than its supported
format, reset the stream position, and use the previous version's
`ReadAndCreate()` method. Call `ConvertToNewest()` on the resulting old-format
file info. Repeat this pattern when another version is added, so each reader
only needs to know how to read its own format and hand older files to the
previous reader.

Set the new version's oldest-supported BLB version to the correct boundary.
Keep it consistent with the older format's supported-version boundary so each
file version is selected by the version it introduced.

## 5. Update application-level serialization

Review the application-level read and write code as well as the data classes.
For example, `FileSystemInternal` writes the file header and each level's
serialized data, while the versioned data classes handle their own binary
values. Update every affected reader and writer so both sides agree on the
new layout. Keep writing through `NewestFileData` so newly saved files use the
current format.

## Checklist

- [ ] The former newest namespace is now its explicit `FileV#_#Data` namespace.
- [ ] A new data file uses the `NewestFileData` namespace.
- [ ] New or changed data fields are handled by the relevant readers and writers.
- [ ] The previous newest `FileInfo` converts to the new format in
      `ConvertToNextVersion()` and participates in the conversion chain through
      `ConvertToNewest()`.
- [ ] The current newest `FileInfo` returns itself from both conversion methods.
- [ ] Older-file detection, supported-version boundaries, and conversion
      routing are updated.
- [ ] Existing file versions remain readable.
