AssetHawk Server: one shared asset list for everyone who uses AssetHawk, with a web panel to manage accounts. Optional: AssetHawk works fine on its own.

- **AssetHawkServer-<version>-Setup.exe**: Windows installer (runs as a Windows service, web panel on port 8594).
- **AssetHawkServer-<version>-win-x64.zip**, **-linux-x64.tar.gz**, **-linux-arm64.tar.gz** (Raspberry Pi): standalone builds with install scripts.
- Docker: `docker run -d -p 8594:8594 -v assethawk-data:/data ghcr.io/adamglassner/assethawk-server`

Also available to admins in the **Bytehawk Studio Launcher** (Bytehawk Servers). See server/README.md.
