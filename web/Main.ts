import "@/Index";
import "@/Input";
import { mount } from "svelte";
import App from "./App.svelte";

const app = mount(App, {
        target: document.getElementById("app") as HTMLElement,
        intro: true,
});

export default app;
