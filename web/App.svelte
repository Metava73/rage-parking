<script lang="ts">
        import Theme from "@/Theme.svelte";
        import Menu, { MenuNav, type NavRow as Row, type NavTab as Tab } from "@/Menu.svelte";
        import { callback, events, pushEscape } from "@/Index";

        type Status = "stored" | "outside" | "impound";
        type Vehicle = { id: number; plate: string; model: string; name: string; stored: Status };
        type Sent = { vehicles: Vehicle[]; title: string; readonly: boolean };

        let shown = $state(false);
        let data = $state<Sent>({ vehicles: [], title: "", readonly: true });

        function vehicleRows(statuses: Status[]): Row[] {
                const rows: Row[] = data.vehicles
                        .filter((vehicle) => statuses.includes(vehicle.stored))
                        .map((vehicle) => {
                                const action = !data.readonly && vehicle.stored !== "outside";
                                return {
                                        key: `vehicle:${vehicle.id}`,
                                        label: `${vehicle.name} (#${vehicle.id})`,
                                        mark: vehicle.stored === "outside",
                                        shown: { text: vehicle.stored === "stored" ? "In garage" : vehicle.stored === "outside" ? "Outside" : "Impounded" },
                                        note: `Plate ${vehicle.plate}.${data.readonly ? "" : vehicle.stored === "stored" ? " Enter takes it out of your garage." : vehicle.stored === "outside" ? " Drive it and use /park to store it." : " Enter returns it to your garage. Stand at the impound lot."}`,
                                        locked: !action,
                                        press: action ? () => void callback.send("Parking::Client::Choose", { id: vehicle.id, action: vehicle.stored === "stored" ? "spawn" : "return" }).catch(console.error) : undefined,
                                };
                        });
                return rows.length ? rows : [{ key: "none", label: "No vehicles here", locked: true }];
        }

        const tabs = $derived<Tab[]>([
                { key: "garage", label: `Garage (${data.vehicles.filter((vehicle) => vehicle.stored !== "impound").length})`, rows: () => vehicleRows(["stored", "outside"]) },
                { key: "impound", label: `Impound (${data.vehicles.filter((vehicle) => vehicle.stored === "impound").length})`, rows: () => vehicleRows(["impound"]) },
        ]);
        const nav = new MenuNav(() => tabs);

        events.on("Parking::Page::Open", (sent: Sent) => {
                data = sent;
                nav.reset(0);
                shown = true;
        });

        events.on("Parking::Page::Close", () => (shown = false));

        $effect(() => (shown ? pushEscape(() => (nav.sub ? nav.back() : void callback.send("Parking::Client::Exit").catch(console.error))) : undefined));

        function onkeydown(e: KeyboardEvent) {
                if (shown && !nav.travel(e)) {
                        nav.act(e);
                }
        }
</script>

<svelte:window {onkeydown} />

<Theme />
{#if shown}
        <Menu title={data.title} tabs={nav.tabs} tab={nav.tab} rows={nav.rows} bind:index={nav.index} bind:top={nav.top} ontab={nav.openTab} onchoose={nav.choose} />
{/if}
