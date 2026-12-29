![Dice & Dimensions — turn-based rpg    /    mixed reality](docs/cover.svg)

**Turn your room into a dungeon.** Dice & Dimensions is a mixed reality RPG for Meta Quest. Choose a fighter or a wizard, face monsters in your own space and use physical gestures to activate abilities during turn-based encounters.

**Unity 6000.6.2f1** · C# · Meta XR MR Utility Kit · OpenXR · Russian in-game UI

[Gameplay](#gameplay) · [Quick start](#quick-start) · [Code guide](#code-guide)

## Gameplay

- **Your room defines the arena.** The game reads the floor outline, walls, openings and furniture from the headset’s saved room model.
- **Your class changes your turn.** Choose weapons or spells, select a target and let the combat rules resolve the action and dice rolls.
- **Your hands trigger abilities.** The game uses tracked Touch controllers to read grip pressure, position and movement.

### How a gesture becomes an action

Once the fighter unlocks **Adrenaline**, hold both grips and bring the controllers close together without letting them touch. The game checks three conditions before activating the ability.

| Input | Condition |
| --- | --- |
| Tracking | Both controllers are tracked and both grips are held |
| Distance | Less than 13 cm between tracked hand positions |
| Motion | Relative speed above 0.6 m/s |

The speed check keeps the ability from triggering when the player simply rests their hands together. See [PlayerCombat.cs](Assets/DiceAndDimensions/Scripts/Game/Player/PlayerCombat.cs) for the gesture logic.

## Quick start

1. Clone the project with `git clone https://github.com/Rail1003/Dic_Dim.git`.
2. Install **Unity 6000.6.2f1** with **Android Build Support**, the Android SDK & NDK tools and OpenJDK.
3. Add the **Dic_Dim** folder in Unity Hub. Let Unity restore the packages listed in [manifest.json](Packages/manifest.json), including Meta XR MR Utility Kit.
4. Open [DiceAndDimensions.unity](Assets/DiceAndDimensions/Scenes/DiceAndDimensions.unity). In **File → Build Profiles**, switch to Android and check that this scene is enabled.
5. Connect a developer-enabled Meta Quest headset, authorize USB debugging and choose **Build and Run**.

> **Room setup**  
> Complete Space Setup on the headset and grant the app access to spatial data. If the arena does not appear, check that the saved room includes a floor boundary and that you are inside the scanned area.

## Code guide

The project separates headset input and room data from combat rules. To follow an action from a controller to a turn outcome, start with these files.

| Layer | Entry points |
| --- | --- |
| Headset and room | [MetaPlatform](Assets/DiceAndDimensions/Scripts/Game/Meta/MetaPlatform.cs) reads Touch input and converts MRUK anchors into a room model. |
| Interaction | [Hand](Assets/DiceAndDimensions/Scripts/Game/Player/Hand.cs) tracks held items. [PlayerCombat](Assets/DiceAndDimensions/Scripts/Game/Player/PlayerCombat.cs) interprets player actions. |
| Rules | [CombatEngine](Assets/DiceAndDimensions/Scripts/Rules/CombatEngine.cs) checks targets and resolves attacks. [TurnManager](Assets/DiceAndDimensions/Scripts/Rules/TurnManager.cs) tracks turn phases. |
| Progression | [Campaign](Assets/DiceAndDimensions/Scripts/Rules/Campaign.cs) defines the sequence of encounters. |

---

**Rail Musin** · Unity developer · [Explore Morskoy Boy, my naval combat simulator](https://github.com/Rail1003/Mor_Boy)
