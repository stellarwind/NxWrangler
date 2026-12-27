<p align="center"><img src="assets/nxwrangler.png" width="220" alt="NxWrangler geometric cowboy fox emerging from an archive box"></p>
<h1 align="center">NxWrangler</h1>

Extract RomFS and ExeFS from Nintendo Switch NSP and NSZ packages. Supply a matching update to extract the patched files in one pass.

## Windows x64

Download the ZIP from [Releases](https://github.com/stellarwind/NxWrangler/releases/latest), extract it, and open PowerShell in that folder. The executable includes the .NET runtime.

~~~powershell
.\nxwrangler.exe base.nsz --update update.nsp -k prod.txt -o Patched
.\nxwrangler.exe base.nsp -k prod.txt -o Base
.\nxwrangler.exe --help
~~~

Use trusted dumps and keys you are authorized to use. Supply a standard prod.keys text file with one `name = hexadecimal_value` entry per line. The default path is `prod.txt` in the working directory. No keys or games are included. Keep keys, tickets and extracted content private.

## Options

| Option | Effect |
| --- | --- |
| `-u, --update FILE` | Apply one matching NSP or NSZ update to an NSP or NSZ base. |
| `-k, --keys FILE` | Read production keys from a local file. |
| `--titles FILE` | Read an optional title.keys file. |
| `-o, --output DIR` | Write to a new directory. Defaults to `<input>-extracted` beside the base. |
| `--keep` | Retain expanded archives under `package` and `update-package`. |
| `--unpack` | Unpack one package, expanding NCZ to NCA. No keys required. |
| `--raw` | Copy one package’s entries exactly as stored. No keys required. |

Choose at most one of `--keep`, `--unpack` and `--raw`. Only default extraction and `--keep` accept an update.

Each matching program gets a directory named `<archive>.program` with `romfs` and `exefs` as available. An update can reference base data. Sections absent from the update come from the base. If no program matches, extraction fails. The output is a directory tree, not a repacked NSP.

Allow space for both expanded inputs, extracted files and the largest compressed entry. Interrupted runs may leave a `.partial-` directory. Exit codes are 0 for success, 1 for errors and 2 for missing input.

## Scope and testing

Windows x64 builds are tested with synthetic fixtures, including BKTR relocation, replacement ExeFS, missing sections, mismatched updates and encrypted headers. Real game compatibility is unverified. Split inputs, personalized tickets and DLC filesystem export are unsupported. Package unpacking alone does not authenticate content.

## Build and test

Use the .NET 8 SDK. The fixture tests also require Python 3.14 and the Python cryptography package.

~~~powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o bin/publish
python test.py bin/publish/nxwrangler.exe
~~~

NxWrangler uses [LibHac](https://www.nuget.org/packages/LibHac/0.19.0) for filesystems and [lib-nx-kit](https://github.com/Nickel42/lib-nx-kit) for [NCZ decompression](https://github.com/nicoboss/nsz/blob/master/docs/formats.md). See Libraries.txt, dotnet-license.txt and ThirdPartyNotices.txt for dependency notices.

## License

NxWrangler is licensed under the [MIT License](LICENSE).

## Disclaimer

🤠 **NxWrangler is 100% vibe-coded.** AI wrote the app and its tests.
