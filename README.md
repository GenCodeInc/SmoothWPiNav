🌀 SmoothWPiNav

SmoothWPiNav is a C# utility that takes standard iNav .mission files and generates smoothed versions with gentle, curved waypoint transitions.
🟡 Currently supports only <missionitem> tags with the action type WAYPOINT.
Other mission item types (e.g., TAKEOFF, LAND, RTH) are preserved but not smoothed.

Any .mission file you drop into the Missions/ folder will automatically be processed, and a new *-smooth.mission file will be created beside it.

📘 Overview

iNav’s flight controller flies in straight lines between waypoints.
This tool simulates spline-like arcs by adding intermediate waypoints to round corners, producing smoother flight paths that look more cinematic without changing your existing workflow.

Input: a normal .mission XML from iNav Mission Planner

Output: a new .mission with smooth, precomputed corner arcs

Each smoothed mission:

Retains your altitudes, speed (parameter1), and actions (WAYPOINT, LAND, etc.)

Preserves header elements like <version> and <mwp> (map center & zoom)

Never modifies the original file

🧩 How It Works

The program loads every mission from your Missions/ folder.

It parses all <missionitem> nodes, but only WAYPOINT actions are processed for curvature.

Where a turn angle falls between your configured min/max range, the sharp corner is replaced with a series of small linear waypoints forming a smooth arc.

The smoothed mission is written as originalname-smooth.mission.

⚙️ Configuration

Tuning is done through MissionCurverOptions:

Option	Description	Default
ArcPtsPer90	Number of points per 90° of turn. Higher = smoother, slower.	8
DefaultRadiusM	Desired curve radius (meters).	15.0
MinLegKeepM	Skip corners where a leg is shorter than this (meters).	3.0
PreserveAltAtCorner	Keeps the middle waypoint altitude fixed at the original corner’s altitude.	false
MinTurnDeg / MaxTurnDeg	Only smooth corners between these angles.	20° / 160°
MaxArcFractionOfShortLeg	Fraction of the shorter leg allowed for arc tangents.	0.5
AcuteTangentBoost	For acute (<90°) turns, scales tangent length outward.	0.8
MinTangentM	Minimum tangent length to prevent micro arcs.	4.0
AcuteMinSagittaM	Prevents overly tight bulges for small angles.	6.0
Debug	Print arc geometry and diagnostic info to console.	false
🗺️ Notes

Only WAYPOINT actions are smoothed.
Other items (e.g., LAND, TAKEOFF, RTH) remain in place but are skipped during curvature generation.

Speed (parameter1) and altitude values are preserved exactly as in the XML — iNav expects them in cm/s and cm, respectively.

The <version> and <mwp> tags are retained, ensuring map centering and zoom behave identically when reopened in iNav Mission Planner.

🚀 Usage

Place your .mission files in the Missions/ folder.

Run the SmoothWPiNav app.

Each .mission will produce a corresponding smoothed file in the same folder:

Missions/
├── BeachFlight.mission
└── BeachFlight-smooth.mission

🧠 Behind the Scenes

iNav doesn’t support true onboard spline paths — it flies straight legs between points.
SmoothWPiNav simulates spline motion by inserting micro-waypoints between sharp turns.
The tighter your turn or faster your flight, the denser the point spacing required for a visually fluid arc.

Would you like me to add a small example mission snippet (3 WPs → smoothed 15 WPs) at the bottom to visually show what it does?
