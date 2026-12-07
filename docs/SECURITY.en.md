# How neapnote protects your entries

This page explains what the encryption in neapnote protects and where it does not help. The first part needs no technical knowledge; the details come at the end.

neapnote is a free hobby project. Using it is voluntary and your own responsibility, without warranty.

## In short

- Your entries stay on your phone. neapnote has no server and no account and cannot access the internet.
- They are stored encrypted. Someone who gets a copy of the file sees on which days and at what time entries were saved in which module, and for values from Health Connect which kind (such as heart rate or steps), from which app and from when to when. They do not see what you entered or the values.
- A backup file is locked with your passphrase. Without it, nobody can open the file, not even neapnote.
- neapnote has **no lock of its own**. Whoever can unlock your phone can open neapnote and read everything. Your phone’s screen lock protects it.
- A report (PDF) and a CSV export are **not** encrypted.

## What the encryption protects

It protects the content of your entries in three cases:

**If someone gets a copy of the database file.** Android already keeps the storage of each app apart from other apps. neapnote’s encryption is an extra layer for the case that a copy of the file gets out anyway, for example when the phone’s storage is read out with special tools. In the file they see, for example, that a “Crash” entry was saved on 3 March at 21:14, and that Health Connect delivered a heart rate measurement from a certain app on 4 March at 10:12. They do not see what you entered or measured: no values, no symptoms, no notes. The key to read it never leaves your phone.

**If someone gets your backup file.** Example: you saved it to a cloud storage, and someone gets access to it. Without the passphrase, the file is just random-looking data. Only its name (with the date it was made) and its size can be seen; nothing inside is readable, not even the days.

**If someone changes the file.** If a record is changed or copied to another place in the file, neapnote notices this when reading it and does not show wrong values. Not noticed are a deleted record and an older version of a record that is put back.

## Where it does not help

- **An unlocked phone.** neapnote has no PIN or fingerprint lock of its own. Anyone who can use your unlocked phone can open neapnote. A screen lock on your phone protects against this.
- **Report and CSV.** These are made for others to read, for example your doctor, and are not encrypted. Whoever has the file can read it. When you share it, it goes to the app you choose, and a copy stays in neapnote’s storage until the next start of the app or the next share.
- **Days, times and kinds.** As described above, a copy of the database file shows when which module had an entry and which kinds of values Health Connect delivered when, from which app.
- **The log.** neapnote keeps a technical log without health data (up to 768 KiB). It does show when the app was used.
- **Malicious apps with full access.** If someone has taken full control of your phone (for example through malware with root access), they can read your entries the same way neapnote does.
- **Clipboard and keyboard.** A copied passphrase is removed from the clipboard after 60 seconds, but a clipboard manager or keyboard history can keep it. Your keyboard app may learn words you type into notes or own items.
- **The overview of recent apps.** From Android 13 it shows no preview of neapnote; on older versions it shows a small picture of the last screen.
- **Health Connect itself.** Values that neapnote reads stay in Health Connect under its rules. neapnote protects only its own copy.
- **A lost passphrase.** Without it, a backup file cannot be opened. There is no reset and no copy of the passphrase anywhere.
- **A lost phone without a backup.** The key stays on the phone and cannot be copied. Without a backup, the entries are then gone. A backup can protect against loss.

## How strong is the passphrase?

When you create a backup, neapnote suggests six random words, such as “*lantern pebble orbit …*”. They come from a list of 1,024 words and are all different. That gives about 1,000,000,000,000,000,000 possible combinations (about 2⁶⁰).

To try a single guess, a computer has to repeat a calculation 600,000 times. This makes guessing slow on purpose: even a fast graphics card manages only about ten thousand guesses per second (an estimate). Trying half of all combinations would take it far longer than a human life.

You can also choose your own passphrase (at least 12 characters). How strong it is then depends on you: a short, common or personal phrase can be guessed much faster than six random words.

## Technical details

**On the phone**
- At first start, neapnote creates a random 256-bit key (the data key).
- The data key is itself encrypted with a key in the Android Keystore. That key cannot be read out, not even by neapnote; it can only be used on this phone. Where the phone has a separate security chip (StrongBox), the key is kept there.
- The Keystore key is not tied to the screen lock. Changing or removing the screen lock therefore does not make the entries unreadable, but it is also not an extra protection.
- Each record is encrypted on its own with AES-256-GCM, with a new random 12-byte nonce for every write and a 16-byte tag. Additional authenticated data binds each record to its table and row (for entries also to day and module), so records cannot be swapped or moved unnoticed.
- Not detected: a deleted row, an older state of the same row and changed time columns or backup marks outside this binding.
- Unencrypted in the database are only the columns it needs to find and match records: for entries ID, day, module, times of creation and change, and format version; for raw Health Connect values ID, day, type, source app, start, end and whether the value came from a backup; for daily values the day; for settings the name (for set-aside unreadable settings also the time).
- Outside the database lie, unencrypted: a copy of the reminder time and the chosen language (so the reminder and the first screen work before the database is open), the log (IDs, counts, durations and types of errors, no health data) and a shared report or CSV until the next start or share. A shared backup and the safety copy before a restore are encrypted.
- If the key and the database do not match, neapnote deletes nothing and does not create a new key without asking.
- Android’s own backup and device transfer are switched off for all of neapnote’s data.

**Backup file (`.neapbak`)**
- The key comes from the passphrase with PBKDF2-HMAC-SHA256, 600,000 iterations and a random 16-byte salt. The number of iterations is stored in the file, so it can be raised later.
- The content is compressed and encrypted with AES-256-GCM. The header (format, iterations, salt, nonce) is authenticated as well.
- A wrong passphrase and a changed file look the same: the file is not opened.

**Building blocks**
- The algorithms come only from .NET (`System.Security.Cryptography`: AES-GCM, PBKDF2 and the system’s random number generator) and, for the key in the Android Keystore, from Android itself. neapnote implements no algorithm itself and uses no third-party cryptography library; its own code only puts these building blocks together (file formats, nonces, binding of records).
- The source code is open (GPL-3.0). Tests check, among other things, that no health data lands in plaintext in the database (also after deleting) or in the logs, and that old backup files stay readable.

## What has not been done

neapnote has **not** been checked by an independent security audit. This page describes how the code works; nobody outside the project has checked it.
