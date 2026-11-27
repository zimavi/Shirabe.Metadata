# Shirabe.Metadata

The reference implementation of the [Shirabe Metadata Format](https://github.com/zimavi/Shirabe.Client/wiki/Metadata-Standard)
(`.shirabe.json`): read, check, resolve and write music metadata documents. .NET 10, no dependencies.

```
dotnet add package Shirabe.Metadata
```

```csharp
using Shirabe.Metadata;

var path = SidecarFile.PathFor("song.flac"); // song.flac.shirabe.json

if (!MetadataDocument.TryParseFile(File.ReadAllText(path), out var documents, out var error))
    Console.WriteLine(error); // not readable JSON
else
    foreach (var problem in documents.SelectMany(d => d.Validate()))
        Console.WriteLine(problem);
```

Reading does not judge: a document that breaks the standard is still read, and `Validate()` says what is wrong.
Members and fields this library does not understand are kept and written back unchanged.

## License

Apache-2.0, see [LICENSE.txt](LICENSE.txt).
