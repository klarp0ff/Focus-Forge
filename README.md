# Focus Forge

[Русский](docs/README.ru.md) · [User guide / Руководство](docs/guide.md) · Windows x64 · Version 0.5.2

**Build a national focus tree for Hearts of Iron IV from an alternate history scenario.** Choose a country, describe the turning point and decide how many political paths to offer. Review the generated tree, edit individual rewards and install it as a local mod for a new 1936 campaign.

**Download** the Windows app from **Releases → v0.5.2 → Assets → `FocusForge-0.5.2.exe`**. You can run it from its own folder. The source archives are for building the editor yourself.

![Focus Forge showing a 96-focus Soviet tree with four political paths](docs/images/editor-en.png)

## Your first scenario

1. Install Hearts of Iron IV and .NET Framework 4.8 on Windows x64. In the Paradox Launcher, create a local mod named **Focus Forge** with the folder name `Focus_Forge`. The editor uses the launcher's `Focus_Forge.mod` file to locate it. Use a dedicated mod without a Workshop ID.
2. Open Focus Forge. Choose the same language you use in HOI4. Pick **Ollama** with a local model such as `qwen2.5:7b`, or enter your own key for OpenAI, OpenRouter or DeepSeek.
3. Choose `SOV`, **Flexible**, **36 focuses** and **2 paths**. Try this prompt.

```text
A strike in Leningrad splits the cabinet. One faction backs workers' councils.
The other wants a technocratic government. Give each a different answer
to the coal shortage and let both paths fund a new railway to the Urals.
/leader 2 Marina Volkova
```

4. Select **Generate tree**. Double-click a focus to edit it. Check leaders, effects and targets before saving the project as JSON outside the game and mod folders.
5. Close HOI4, click **Install** and confirm the summary. Enable Focus Forge in your launcher playset and start a new 1936 campaign.

## What you can change

- **Focus trees** start at five focuses. Larger trees can cover industry, army, air force, navy, domestic policy and foreign policy. Choose a classic single path or multiple competing paths.
- **Political outcomes** include leadership changes, portraits, flags and map colors. Put commands on separate lines to require a named leader (`/leader 2 Marina Volkova`), a civil war (`/civilwar`) or a war against a specific country (`/war FRA`).
- **Decisions and events** can follow individual focuses. Choose domestic reports or world news, edit their text and rewards, and supply images.
- **New in 0.5.2** - choose the three focus icons on the 1936 country card or let the editor select them. Reinstall an existing project to update the card without another AI request. This requires an existing country card in that scenario.

## Data, costs and compatibility

Local generation with Ollama requires a running local model and no API key. Cloud providers receive the prompt and may charge for generation. Check prices, estimates and the session limit before sending a request. Optional Wikimedia Commons searches send search terms over the internet. Saved JSON contains scenario text and any embedded images. It excludes the API key.

One Focus Forge tree can be active at a time. Mods that change the same country, decisions or 1936 bookmark can conflict. To keep the game's original country card, disable the override under **Country card** and reinstall. **Restore original focuses** asks for confirmation and archives generated files in `.focusforge\history` inside the mod.

## Build from source

The editor uses C# 5, Windows Forms and GDI+. Run Windows PowerShell from the repository root with .NET Framework 4.8 installed.

```powershell
.\build.ps1 -Test
```

This builds `Focus Forge 0.5.2.exe` and runs the test suite with simulated services and temporary mod folders. Omit `-Test` to build just the editor. After testing, you can optionally check the exported sample with Python 3.

```powershell
python verify_mod.py work/teststage 24 --tag SOV --anarchism
```

Application code is in [src](src/), test fixtures and checks in [tests](tests/). Focus Forge is an independent fan project. The game and AI models are separate downloads.
