# PDF reading and writing

## Reading a list

```mermaid
flowchart LR
    F[PDF] --> T[PdfText<br>lines of text]
    F -- only pictures --> O[PictureReader<br>Windows text recognition]
    O --> T
    T --> I[ListImport<br>units, quality, options]
    I --> A[Army as XML]
    I --> M[What did not fit]
```

1. **`PdfText`** is a small PDF reader. It finds the objects of the file, undoes their compression, follows the drawing instructions of each page, and puts the letters together to words and lines by their place on the page.
2. **`ListImport`** splits the lines into platoons and units. It looks each name up in the army books by likeness, and chooses the book in which most units are found.
3. For each unit it looks for the options that explain both the words **and the points**. If the points come out right, the unit was understood.
4. Everything else is put into the message to the player.

Files are not trusted: sizes and depths are limited, and a damaged file gives a message.

## Writing a list

`ListExport` writes a PDF directly, with the fonts that every PDF reader has. The army file is attached inside as `army.xml`. When the program imports a PDF with such an attachment, it takes that and does not need to read the text.

## Tests

`ListImportTests` and `ListExportTests` cover both directions. Lists from Warlord's army builder are not in the repository, because PDFs are kept out of it.
