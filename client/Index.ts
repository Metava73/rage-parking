const page = engine.createBrowser('rsc://rage-parking/build/web/index.html')!;
let open = false;

function close() {
        if (!open) {
                return;
        }
        open = false;
        page.setFocus(false);
        page.emit('Parking::Close');
}

engine.onServer('rage-parking:notify', (text: unknown) => {
        ui.notify(String(text));
});

engine.onServer('rage-parking:list', (vehicles: unknown, title: unknown, readonly: unknown) => {
        if (page.hasFocus() && !open) {
                return;
        }
        open = true;
        page.setFocus(true);
        page.emit('Parking::Open', { vehicles, title: typeof title === 'string' ? title : 'Your Vehicles', readonly: readonly === true });
});

page.on('Parking::Exit', () => {
        close();
        return true;
});

page.on('Parking::Choose', (data: { id?: unknown; action?: unknown }) => {
        if (typeof data?.id === 'number') {
                engine.emitServer(data.action === 'return' ? 'rage-parking:return' : 'rage-parking:spawn', data.id);
        }
        close();
        return true;
});

engine.onCall('rage-parking:model', (model: unknown) => vehicles.known(String(model)));
