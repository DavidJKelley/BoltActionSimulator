# Design decisions

| Decision | Why | What it costs |
|---|---|---|
| The engine asks players and does not know who they are | One engine for people, the computer, simulations and online games | Every decision needs a method or a question |
| All chance comes from one seeded `Dice` | Runs can be repeated, replays and online play work | Nothing in the engine may depend on time or order of hashing |
| Online, only decisions travel | Small messages, and a server that needs no rules | Both copies must calculate exactly the same, so versions must match |
| The server makes new dice after each decision | Nobody can know the dice before deciding | One call to the server for each decision |
| The server keeps everything in memory and small files | No database to set up or pay for | One instance only |
| Army files are complete in themselves | An army still plays after its book changed | Points can be out of date, so the builder reports differences |
| Books and battlefields are XML files | They can be corrected without a programmer | They have to be checked when they are read |
| The computer player estimates and does not search | Fast enough for hundreds of games, and its choices can be explained | No combined plans |
| The phone compiles the Windows source files | One game to maintain. A new rule is on the phone with the next build | A small replacement of WPF has to be kept |
| The phone shows the game in a web view | One page for Android and iPhone, which also runs in a browser on the PC | Needs an up-to-date web view |
| No packages for 3D, video, PDF or sound | Nothing to update or license, and a small installer | More code of our own |
| The phone version leaves out simulations | They need minutes of full processor power | Armies are compared on the PC |

## Warlord's material

The repository holds names, options and points of units, and descriptions of rules in our own words. It does not hold Warlord's rulebook, army books or PDFs, and `.gitignore` keeps PDFs and ebooks out. Ask Warlord Games before you put the program in a public app store.
