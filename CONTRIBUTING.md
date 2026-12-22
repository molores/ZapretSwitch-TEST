# Contributing

The most useful contribution needs no code: [report whether the app works with your provider](https://github.com/towalet/ZapretSwitch/issues/new?template=provider.yml).

For code:

1. Run `.\build.ps1` once. It downloads the bundled parts and builds the installer.
2. Make the change. Every visible text goes in `src/Texts.cs`, in Russian and English.
3. Run `.\tests\run.ps1`. It installs nothing and needs no administrator rights.
4. Open a pull request that says what changes for the user.

Problems with a bypass strategy itself belong to [zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube). This project ships its strategies unmodified.
