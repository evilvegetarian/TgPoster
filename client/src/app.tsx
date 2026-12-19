import {Outlet} from "react-router-dom";
import {QueryClient, QueryClientProvider} from "@tanstack/react-query";
import {ReactQueryDevtools} from "@tanstack/react-query-devtools";
import {ThemeProvider} from "next-themes";
import {AuthProvider} from "@/auth-context.tsx";
import {Toaster} from "@/components/ui/sonner.tsx";

const queryClient = new QueryClient({
    defaultOptions: {
        queries: {
            retry: 1,
            staleTime: 1000 * 60 * 5,
        },
    },
});

export function App() {
    return (
        <ThemeProvider attribute="class" defaultTheme="system" enableSystem disableTransitionOnChange>
            <AuthProvider>
                <QueryClientProvider client={queryClient}>
                    <Outlet/>
                    <Toaster/>
                    <ReactQueryDevtools initialIsOpen={false}/>
                </QueryClientProvider>
            </AuthProvider>
        </ThemeProvider>
    );
}

