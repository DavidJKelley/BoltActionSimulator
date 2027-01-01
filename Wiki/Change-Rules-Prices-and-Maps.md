# Change rules, prices and maps

**XML FILES** on the main window opens the folder with the game's files. Make a copy of a file before you change it. The phone version has the files it was built with.

## House rules

`RuleSettings.xml` holds values such as the distance for reaction fire or the roll for a medic, each with a line that explains it. Change a value and save. It counts from the next game. In a game against a person, the values of the one who offers the game count for both.

## A price or a unit in an army book

`Books` has one file for each book. Correct a price or an option, or add a unit: the existing entries show how, and [Data files](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Data-Files) explains the format. Units already in an army keep the points they were saved with, and the army builder reports the difference.

## A ground picture of your own

Put a .jpg or .png in `Maps`. Its file name then appears in the list of maps in the scenario builder. Three to two fits the usual table. The picture is only for looks.

## Links to the store and to Wikipedia

`Shop.xml` and `Wiki.xml` connect units to pages. If a page is gone, change its line or take it out.

## When a file has a mistake

The game names the file and the line, and goes on without that file.
