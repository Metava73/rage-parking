const page = engine.createBrowser("rsc://rage-parking/build/web/index.html")!;
let open = false;

function close() {
        if (!open) {
                return;
        }
        open = false;
        page.setFocus(false);
        page.emit("Parking::Web::Close");
}

engine.onServer("Parking::Client::List", (list: unknown, title: unknown, readonly: unknown, tab: unknown) => {
        if (page.hasFocus() && !open) {
                return;
        }
        open = true;
        page.setFocus(true);
        page.emit("Parking::Web::Open", { vehicles: (Array.isArray(list) ? list : []).map((vehicle: { model?: unknown }) => ({ ...vehicle, name: vehicles.name(String(vehicle.model)) || String(vehicle.model) })), title: typeof title === "string" ? title : "Your Vehicles", readonly: readonly === true, tab: tab === "impound" ? "impound" : "garage" });
});

page.on("Parking::Client::Exit", () => {
        close();
        return true;
});

page.on("Parking::Client::Rename", (data: { id?: unknown; nickname?: unknown }) => {
        if (typeof data?.id === "number" && typeof data.nickname === "string") {
                engine.emitServer("Parking::Server::Rename", data.id, data.nickname);
        }
        return true;
});

page.on("Parking::Client::Choose", (data: { id?: unknown; action?: unknown }) => {
        if (typeof data?.id === "number") {
                engine.emitServer(data.action === "return" ? "Parking::Server::Return" : "Parking::Server::Spawn", data.id);
        }
        close();
        return true;
});

engine.onCall("Parking::Client::Model", (model: unknown) => vehicles.known(String(model)));

engine.onCall("Parking::Client::Name", (model: unknown) => vehicles.name(String(model)) || "");

let impound: { x: number; y: number; z: number; radius: number } | undefined;
let prompted = false;

engine.callServer("Parking::Server::Location").then((area: { x?: unknown; y?: unknown; z?: unknown; radius?: unknown }) => {
        if ([area?.x, area?.y, area?.z, area?.radius].every((value) => typeof value === "number")) {
                impound = area as { x: number; y: number; z: number; radius: number };
        }
}).catch((error: unknown) => console.log(`Parking: the impound spot couldn't be read: ${error}`));

timers.every(250, () => {
        if (!impound) {
                return;
        }
        const [x, y, z] = getEntityCoords(playerPedId(), false) as number[];
        const near = !open && !page.hasFocus() && isPedOnFoot(playerPedId()) && (x - impound.x) ** 2 + (y - impound.y) ** 2 + (z - impound.z) ** 2 <= impound.radius * impound.radius;
        if (near !== prompted) {
                prompts.setAt("Parking::Client::Impound", near ? "Open the impound" : "", impound.x, impound.y, impound.z, near);
                prompted = near;
        }
        if (near && prompts.pressed("Parking::Client::Impound")) {
                prompts.setAt("Parking::Client::Impound", "", 0, 0, 0, false);
                prompted = false;
                engine.emitServer("Parking::Server::Impound");
        }
});
