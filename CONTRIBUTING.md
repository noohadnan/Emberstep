# Contributing to Emberstep

Thanks for helping. You can report a bug, review a pull request, fix something or add to the game. Beginners are welcome, and so are changes made with AI tools as long as you have run them yourself.

## Report a bug or suggest an idea

[Open an issue](https://github.com/noohadnan/Emberstep/issues). For a bug, include:

- what you did, what happened and what you expected
- where you were (the ward name is at the top of the screen) and which weapon you held
- your computer, and whether you ran the Editor or a build
- any red errors from the Unity Console, and a screenshot or clip if it's visual

For anything big, such as a new weapon, opponent or ward, open an issue before you build it so the work isn't wasted.

## Make a change

1. Fork the repository on GitHub, clone your fork and open it in Unity **6000.7.1f1**. The [README](README.md#play-it-from-source) has the steps. Another Unity version rewrites many files, so please don't upgrade as part of another change.
2. Make a branch:

   ```bash
   git switch -c short-name-for-your-change
   ```

3. Make one change per branch. [AGENTS.md](AGENTS.md) shows where things live and how to add a weapon, person, prop or ward.
4. Check it (see below).
5. Commit, push to your fork and open a pull request to `main`.

## Check it before you open a pull request

There are no automated tests or CI yet, so these checks are what we have:

- [ ] The Unity Console shows no red errors, in Edit Mode or Play Mode.
- [ ] You played the part you changed in `Assets/GameDev.unity`.
- [ ] For combat changes: you fought the duelist, and tried every weapon you touched.
- [ ] For town changes: `python3 ArtSource/town_plan.py` lists `none` under `PROBLEMS`, and you walked through the area.
- [ ] For new content: telemetry is updated, registry first and code second.
- [ ] `git status` shows only files you meant to change, and every new asset has its `.meta` file.

## Things that catch people out

- **The scene is one large file.** `Assets/GameDev.unity` is hard to merge. Say in your issue or pull request that you are changing it, keep the change small and don't save it by accident.
- **The town is generated.** Anything moved by hand under the `Environment` object is lost the next time the town is placed. Change `ArtSource/town_plan.py` instead.
- **Models are generated too.** Change the script in `ArtSource/`, then rebuild, and commit both the script and the `.fbx`.
- **Unity edits settings by itself.** A build can change the font asset and render settings. Leave those out unless they are the point of your change.

## In the pull request

Say what changed and why, how you checked it, and what you didn't check. Add before and after pictures for anything visual. Keep commit messages short and plain, such as "Match the HUD district names to the new town's wards".

## Reviewing

Anyone can review. Check out the branch and play it if you can, say what you tried, and separate what must change from what is only a suggestion. Be kind and talk about the work, not the person. The repository owner decides what is merged.

## Assets and rights

Only add work you made or are allowed to share. For anything from elsewhere, give the source, author and license in the pull request and add it to the credits in the README. Say so if an asset was generated with AI. Never commit passwords, keys or personal data.

## License for contributions

Emberstep is under the [GNU GPL v3](LICENSE), with the Unity permission in [NOTICE.md](NOTICE.md). Its owner may also sell it or release it under other terms one day, so contributions need a little more than the GPL. By opening a pull request, you agree that:

- your contribution is available to everyone under the same license as the project
- you keep the copyright in it, and you give the owner, Nooh Adnan, a perpetual, worldwide, irrevocable, non-exclusive, royalty-free and transferable license, with the right to sublicense, to use, copy, change, distribute, sell and relicense it, including commercially and under other terms, without payment to you
- you made it or have the right to submit it on these terms, and you have named anything in it that came from someone else

Please only contribute if you are happy with that.
