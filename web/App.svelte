<script lang="ts">
        import Theme from "@/Theme.svelte";
        import Menu, { MenuNav, type NavRow as Row, type NavTab as Tab } from "@/Menu.svelte";
        import { callback, events, pushEscape } from "@/Index";

        type Status = "stored" | "outside" | "impound";
        type Vehicle = { id: number; plate: string; model: string; name: string; stored: Status; nickname: string | null };
        type Sent = { vehicles: Vehicle[]; title: string; readonly: boolean; tab: "garage" | "impound" };

        let shown = $state(false);
        let data = $state<Sent>({ vehicles: [], title: "", readonly: true, tab: "garage" });
        let search = $state("");
        let searchBox = $state<HTMLInputElement>();

        function vehicleRows(statuses: Status[]): Row[] {
                const rows: Row[] = data.vehicles
                        .filter((vehicle) => statuses.includes(vehicle.stored))
                        .map((vehicle) => {
                                const status = { text: vehicle.stored === "stored" ? "In garage" : vehicle.stored === "outside" ? "Outside" : "Impounded" };
                                const about = `${vehicle.nickname ? `${vehicle.name}, plate` : "Plate"} ${vehicle.plate}.`;
                                const label = `${vehicle.nickname ?? vehicle.name} (#${vehicle.id})`;
                                if (data.readonly) {
                                        return { key: `vehicle:${vehicle.id}`, label, mark: vehicle.stored === "outside", shown: status, note: about, locked: true };
                                }
                                const typed = search.trim();
                                const refused = typed.length > 24 || typed.includes("~");
                                const action = vehicle.stored !== "outside";
                                const choose = () => void callback.send("Parking::Client::Choose", { id: vehicle.id, action: vehicle.stored === "stored" ? "spawn" : "return" }).catch(console.error);
                                const rename = (nickname: string) => void callback.send("Parking::Client::Rename", { id: vehicle.id, nickname }).then(() => (search = "")).catch(console.error);
                                return {
                                        key: `vehicle:${vehicle.id}`,
                                        label,
                                        mark: vehicle.stored === "outside",
                                        shown: status,
                                        note: about,
                                        children: () => [
                                                { key: "use", label: vehicle.stored === "stored" ? "Take out" : vehicle.stored === "outside" ? "Outside" : "Return from impound", locked: !action, note: vehicle.stored === "stored" ? "Takes it out of your garage next to you." : vehicle.stored === "outside" ? "Drive it and use /park to store it." : "Returns it to your garage. Stand at the impound lot.", press: action ? choose : undefined },
                                                { key: "nickname", label: "Nickname", search: true, placeholder: vehicle.nickname ?? "Type a nickname", note: "Up to 24 characters, shown in place of its name." },
                                                { key: "rename", label: typed ? `Rename to ${typed}` : "Rename", locked: !typed || refused, note: refused ? "A nickname is up to 24 characters, without ~." : typed ? undefined : "Type a nickname in the row above first.", press: () => typed && !refused && rename(typed) },
                                                { key: "clear", label: "Clear nickname", locked: !vehicle.nickname, note: vehicle.nickname ? `Shows it as ${vehicle.name} again.` : undefined, press: () => vehicle.nickname && rename("") },
                                        ],
                                };
                        });
                return rows.length ? rows : [{ key: "none", label: "No vehicles here", locked: true }];
        }

        const tabs = $derived<Tab[]>([
                { key: "garage", label: `Garage (${data.vehicles.filter((vehicle) => vehicle.stored !== "impound").length})`, rows: () => vehicleRows(["stored", "outside"]) },
                { key: "impound", label: `Impound (${data.vehicles.filter((vehicle) => vehicle.stored === "impound").length})`, rows: () => vehicleRows(["impound"]) },
        ]);
        const nav = new MenuNav(() => tabs);

        events.on("Parking::Web::Open", (sent: Sent) => {
                data = sent;
                if (!shown) {
                        nav.reset(sent.tab === "impound" ? 1 : 0);
                }
                shown = true;
        });

        $effect(() => {
                void [nav.tab, nav.sub];
                search = "";
        });

        events.on("Parking::Web::Close", () => (shown = false));

        $effect(() => (shown ? pushEscape(() => (nav.sub ? nav.back() : void callback.send("Parking::Client::Exit").catch(console.error))) : undefined));

        function onkeydown(e: KeyboardEvent) {
                if (shown && !nav.travel(e)) {
                        nav.act(e, searchBox);
                }
        }
</script>

<svelte:window {onkeydown} />

<Theme />
{#if shown}
        <Menu title={nav.parent?.label ?? data.title} tabs={nav.tabs} tab={nav.tab} rows={nav.rows} bind:index={nav.index} bind:top={nav.top} bind:search bind:searchBox ontab={nav.openTab} onchoose={nav.choose} />
{/if}
