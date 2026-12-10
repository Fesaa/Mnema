# Native

Mnema doesn't need Docker. Pre-built binaries are published on the [GitHub releases page](https://github.com/Fesaa/Mnema/releases):

Releases are self-contained, there is nothing else to install. Every archive unpacks to a single `Mnema` folder. Nightly builds are published as pre-releases on the same page.

<tabs>
    <tab title="Windows">
        <procedure>
            <step>Download <code>mnema-win-x64.tar.gz</code> from the latest release.</step>
            <step>Extract it to a <b>writable</b> folder, for example <code>C:\Mnema</code>, with <code>tar -xf mnema-win-x64.tar.gz</code> or <a href="https://www.7-zip.org/">7-Zip</a>.</step>
            <step>Run <code>Mnema.exe</code>.</step>
        </procedure>
        <warning>
            Do not place Mnema in <code>Program Files</code>. It is protected, and Mnema needs to write next to the executable.
        </warning>
    </tab>
    <tab title="macOS">
        <procedure>
            <step>
                Download <code>mnema-osx-arm64.tar.gz</code> and unpack it:
                <code-block lang="shell">
tar -xzf ~/Downloads/mnema-osx-arm64.tar.gz -C ~
                </code-block>
            </step>
            <step>
                Remove the quarantine flag, otherwise Gatekeeper refuses to open Mnema and its libraries:
                <code-block lang="shell">
xattr -r -d com.apple.quarantine ~/Mnema
                </code-block>
            </step>
            <step>
                Start Mnema from inside its folder:
                <code-block lang="shell">
cd ~/Mnema
./Mnema
                </code-block>
            </step>
        </procedure>
        <note>
            If macOS still refuses to run the binary, sign it once locally with <code>codesign -s - Mnema</code>.
        </note>
    </tab>
    <tab title="Linux">
        <procedure>
            <step>
                Download the archive matching your architecture and unpack it:
                <code-block lang="shell">
wget https://github.com/Fesaa/Mnema/releases/download/{version}/mnema-linux-{arch}.tar.gz
tar -xzf mnema-linux-{arch}.tar.gz
                </code-block>
            </step>
            <step>
                Start Mnema from inside its folder:
                <code-block lang="shell">
cd Mnema
./Mnema
                </code-block>
            </step>
        </procedure>
    </tab>
</tabs>

Then open `http://localhost:8080` in your browser. The port can be changed, see [](Configuration.md).

On first start Mnema creates `config/appsettings.json` next to the executable. Point `Application:BaseDir` and `Application:DownloadDir` at your real library and download locations before downloading anything, see [](Configuration.md).

## Updating

Stop Mnema, download the new archive, and extract it over the existing folder. Your `config` folder, including `appsettings.json` and the database, is left untouched. Start Mnema again.
