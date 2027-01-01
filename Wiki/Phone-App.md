# Phone app

Phones do not have WPF, but most of the Windows game is WPF code. The phone game compiles **the same source files** against a small replacement of WPF, so that there is only one game to keep up to date.

```mermaid
flowchart LR
    subgraph App on the phone
        A[Core and Windows source files] --> S[Game/Shim<br>the small WPF]
        L[Game/Layouts<br>phone screens] --> S
        S -- messages as JSON --> P[Game/Web<br>page in a web view]
        P -- taps --> S
    end
```

| Folder in `Mobile` | What is in it |
|---|---|
| `Game/Shim` | Classes with the names of WPF's. Controls describe themselves as JSON, and drawings become lists of commands |
| `Game/Layouts` | The phone's screens: what the XAML files are on Windows |
| `Game/App` | What differs: dialogs, files, sound, help, the film |
| `Game/Web` | `game.js` shows the controls as HTML and drawings on a canvas, and reports taps. `film.js` draws the film |
| `Android`, `iOS` | A window with a web view, and what needs the phone: sharing, links, the back gesture |
| `Preview` | The same game in a browser on the PC |

## How it runs

- The shells implement `IPhone`, and hand messages to `Bridge`.
- The game has a thread of its own. After every step `Page` sends what changed, and nothing else.
- The page knows nothing of the rules, and the game nothing of HTML.
- If the phone throws the page away to save memory, the game still runs and fills a new page.
- A modal window works as on Windows: `ShowDialog` keeps working through messages until the window is closed.

## The files

Everything in `Data` travels inside the app as a zip file and is unpacked at the first start of each version. Files that the player changed or removed stay as they are.

## What a change on Windows means here

| Change | What to do |
|---|---|
| Rules, computer player, books, drawing of the table | Nothing. It is in the next build |
| A new button or window | Place it in `Game/Layouts`. The build fails until every named control is there |
| A part of WPF that was not used before | Add it to `Game/Shim`, with the same name |
| A change to the film's shaders in `Gpu.cs` | Change `film.js` too |

Try every change in the preview: `dotnet run --project Preview` in the folder `Mobile`, then open `http://localhost:5178` and make the window narrow.

## What is not in it

Simulations and tournaments, saving a film, text recognition for PDFs of pictures, own ground pictures and changed rule values.
