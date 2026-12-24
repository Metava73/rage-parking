const page = engine.createBrowser('rsc://rage-parking/build/web/index.html')!;
let open = false;

function close() {
        if (!open) {
                return;
        }
        open = false;
        page.setFocus(false);
        page.emit('Parking::Page::Close');
}

engine.onServer('Parking::Client::List', (list: unknown, title: unknown, readonly: unknown) => {
        if (page.hasFocus() && !open) {
                return;
        }
        open = true;
        page.setFocus(true);
        page.emit('Parking::Page::Open', { vehicles: (Array.isArray(list) ? list : []).map((vehicle: { model?: unknown }) => ({ ...vehicle, name: vehicles.name(String(vehicle.model)) || String(vehicle.model) })), title: typeof title === 'string' ? title : 'Your Vehicles', readonly: readonly === true });
});

page.on('Parking::Client::Exit', () => {
        close();
        return true;
});

page.on('Parking::Client::Rename', (data: { id?: unknown; nickname?: unknown }) => {
        if (typeof data?.id === 'number' && typeof data.nickname === 'string') {
                engine.emitServer('Parking::Server::Rename', data.id, data.nickname);
        }
        return true;
});

page.on('Parking::Client::Choose', (data: { id?: unknown; action?: unknown }) => {
        if (typeof data?.id === 'number') {
                engine.emitServer(data.action === 'return' ? 'Parking::Server::Return' : 'Parking::Server::Spawn', data.id);
        }
        close();
        return true;
});

engine.onCall('Parking::Client::Model', (model: unknown) => vehicles.known(String(model)));
