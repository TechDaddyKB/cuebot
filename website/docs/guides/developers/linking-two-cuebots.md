# Linking two Cuebots

Two Cuebots, for example one on your gaming PC and one on your streaming PC, can send each other **signals**. A signal
is a short message with a name, like `go-live`. The other Cuebot can run an action when it arrives. The link goes
through the other Cuebot's [REST API](rest-api.md).

!!! warning "Experimental"
    Linking was tested with two copies of Cuebot inside Cuebot's own tests, but not yet with two real computers. See
    [What's experimental](../help/experimental.md).

!!! tip "Where to find it"
    **Connect** (left rail) › **Servers** › card **Remote instances**. Or press ++ctrl+k++ and type "Remote instances".

![The Remote instances card with the + Instance button](../../assets/screens/card-remote-instances.png)

## Set it up

A link works both ways, so only **one** side has to add the other. Here, **this** computer adds the **other** one.

1. On the **other** computer, go to **Connect > Servers**. Open the **Network and security** card and tick **Allow LAN
   connections**. Open the **Phone app and REST API** card, turn it on and set its **Address** to `0.0.0.0`. Click **Apply and
   restart servers**.
2. On the **other** computer, copy the **Token** from the **Phone app and REST API** card.
3. On **this** computer, go to **Connect > Servers**. Open the **Remote instances** card and click **+ Instance**. Fill in:
    - **Name**: a name for the other Cuebot, like `Gaming PC`. Actions use it to choose where to send a signal;
    - **Host or URL**: the other computer's address on your network, like `192.168.1.20`. A full address like
      `ws://…`, `wss://…`, `http://…` or `https://…` works too;
    - **API port**: the port from the other Cuebot's **Phone app and REST API** card (7475 at the start);
    - **Its API token**: the token you copied.
4. Click **Connect**. **Connect with Cuebot** (ticked at the start) connects by itself every time Cuebot starts.

When you change a setting of a link that is connected, the card says "Changed: press Connect to reconnect with the new
settings." Click **Connect** again.

The other computer now lists this one under **Connected to this instance** on its own **Remote instances** card.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **This instance's name** | The name the other Cuebots see for this one. | Empty (the computer's name) |
| **Remote signals also release 'Wait for local signal'** | A signal from another Cuebot also lets actions go on that wait at a **Wait for local signal** step with the same name. | Ticked |
| **+ Instance** | Adds another Cuebot to link with. | |
| **Name** | A name for the other Cuebot. Actions use it to choose where to send a signal. | New instance |
| **Host or URL** | The other computer's address, or a full web address. | `127.0.0.1` |
| **API port** | The door number of the other Cuebot's REST API. | 7475 |
| **Its API token** | The other Cuebot's REST API token. Hidden on screen. | Empty |
| **Connect with Cuebot** | Connects to this one by itself every time Cuebot starts. | Ticked |
| **Connect** / **Disconnect** / **Remove** | Connects now (again after a change), disconnects, or deletes the link. | |
| **Connected to this instance** | The other Cuebots that connected to this one. | |

## Sending signals

- In an action, use **Remote › Send remote signal**.
- On the other Cuebot, use the trigger **Remote › Remote signal received**, or the step **Wait for remote signal**.
- The triggers **Remote instance connected** and **disconnected** run when the link comes and goes.
- **Remote signals also release 'Wait for local signal'** (ticked at the start): a signal from the other Cuebot also
  lets actions go on that wait at a **Wait for local signal** step with the same name.

## From code

Two [script functions](../../reference/script-functions/remote.md) help in C# and Python too:

- `remote.waitForSignal`: waits for a signal (`timeoutMs`: how long, 30000 = 30 seconds when you leave it out, 0 =
  forever). Gives back the signal, or nothing when the time ran out.
- `remote.getInstances`: lists the linked Cuebots with their state.

`remote.sendSignal` sends one, like the **Send remote signal** step.

The [Remote triggers](../../reference/triggers/remote.md) and [Remote sub-actions](../../reference/sub-actions/remote.md)
pages list every setting and variable.
