# Backups on Google Drive

Cuebot can also copy your [backups](backups.md) to **your own** Google Drive, so they survive if your computer breaks.
For example: your PC dies the week before a subathon, and you get your actions and overlays back on the new one in a
few clicks.

!!! tip "Where to find it"
    **Settings** (left rail, at the bottom) › **Settings** › **Google Drive** (a sub-page, listed under the page name).
    Or press ++ctrl+k++ and type "google drive".

<!-- SHOT: Settings › Google Drive signed in, with the account, the list of backups on Drive and Upload now / Refresh / Restore... (release build) -->

## Set it up

1. Click **Sign in with Google**. Your browser opens Google's sign-in.
2. Pick your Google account and allow Cuebot to save files to your Drive. Changed your mind while the browser is open?
   **Cancel sign-in** stops waiting.
3. Back in Cuebot, the page shows the account you signed in with.
4. Check that **Upload every new backup to Google Drive** is ticked (it is from the start).

From now on, every new backup is also copied to a folder called **Cuebot Backups** on your Drive. And when Cuebot
starts while you are signed in, it uploads the newest backup if Drive does not have it yet.

The Google Drive sign-in is shared by every [profile](../platforms/profiles.md): you sign in once.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Upload every new backup to Google Drive** | Ticked: each new backup is also copied to your Drive. You must be signed in. | Ticked |
| **Keep the newest … backups on Google Drive** | How many backups to keep on Drive (1 to 1000). When there are more, the oldest ones are deleted there. | 10 |
| **Client ID** and **Client secret** (under **Advanced: use my own Google Cloud project**) | Your own Google login key. Leave them empty to use Cuebot's. See [below](#using-your-own-google-cloud-project-advanced). | Empty |

## The buttons

- **Upload now** copies the backup you selected on the **Backups** sub-page to Drive. If none is selected, it copies
  the newest one.
- **Refresh** loads the list of backups on your Drive again.
- **Restore...** gets a backup back from Drive: click the backup in the list first, then **Restore...**. Cuebot
  downloads it and asks **Restore this backup?**, just like a [normal restore](backups.md#getting-a-backup-back).
- **Sign out** forgets your Google sign-in on this computer. Your backups stay on Drive. If Cuebot has no other Google
  sign-in (YouTube, in any profile), it also removes Cuebot's access at Google, also for Cuebot on your other computers.
  Otherwise Cuebot stays listed in your Google account, because removing it could sign out YouTube too. The page tells you.

## What Cuebot can see

Cuebot can only see the files it made itself (Google calls this the
[`drive.file` permission](https://developers.google.com/workspace/drive/api/guides/api-specific-auth)). It cannot look at
anything else in your Drive.

Backups on Drive hold your settings, actions and overlays, but not your sign-ins, tokens or keys. Restoring on another
computer means signing in to your accounts again there.

You can also take Cuebot's access away from Google's side: open your Google Account, **Security**, then **Your
connections to third-party apps & services**, and remove Cuebot (see
[Google's help](https://support.google.com/accounts/answer/13533235)).

## Using your own Google Cloud project (advanced)

Most people can skip this. You need it only when **Sign in with Google** is greyed out: then your Cuebot was built
without a Google app of its own (for example a Cuebot you built yourself).

![Settings › Google Drive in a Cuebot without its own Google app: Sign in with Google is greyed out and Advanced is open](../../assets/shots/help/settings-settings-google-drive.png)

You make your own free "Google app" in Google Cloud, and give Cuebot its login key. You need a Google account; no paid
plan.

**On the Google side** (the names are from Google's console in late 2026; see
[Google's guide for desktop apps](https://developers.google.com/identity/protocols/oauth2/native-app)):

1. Open the [Google Cloud console](https://console.cloud.google.com/) and make a new project (project list at the top ›
   **New project**). Call it something like "Cuebot backups".
2. Go to **APIs & Services** › **Library**, search for **Google Drive API**, open it and click **Enable**
   ([direct link](https://console.cloud.google.com/apis/library/drive.googleapis.com)).
3. Open **Google Auth Platform** ([direct link](https://console.cloud.google.com/auth/overview)). If it asks, click
   **Get started** and fill in **Branding**: an app name (like "Cuebot backups") and your e-mail address.
4. Under **Audience**, choose **External**. Then either add your own Google account under **Test users**, or click
   **Publish app** so it is **In production**.
5. Go to **Clients** › **Create client**. Pick the application type **Desktop app**, give it a name and click
   **Create**.
6. Copy the **Client ID** and the **Client secret** that Google shows.

!!! warning "Publish the app, or sign in again every week"
    While your Google app is in **Testing**, Google ends the sign-in after 7 days
    ([Google's note](https://developers.google.com/identity/protocols/oauth2#expiration)). Publish it (step 4) so the
    sign-in lasts.

**In Cuebot:**

1. Open **Advanced: use my own Google Cloud project**.
2. Paste the ID into **Client ID** and the secret into **Client secret**.
3. Click **Sign in with Google** and allow access. Google may say it has not checked your app: it is your own, so
   that is fine.

To use Cuebot's own Google app again, empty both boxes and sign in again.

## Something wrong?

- **Sign in with Google is greyed out.** This Cuebot has no Google app of its own. Use
  [your own Google Cloud project](#using-your-own-google-cloud-project-advanced).
- **Uploads stopped, or it says to sign in again.** Google ended the sign-in, for example because you removed Cuebot's
  access, changed your password, or your own Google app is still in **Testing**. Click **Sign in with Google** again.
- **Upload now, Refresh and Restore... are greyed out.** You are not signed in. (**Restore...** also needs a backup
  picked in the list.)
- **"Back up first; there is nothing to upload yet."** There is no backup on this computer yet. Make one with **Back up
  now** on the **Backups** sub-page.
