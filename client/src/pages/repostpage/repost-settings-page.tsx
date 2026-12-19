import {Button} from "@/components/ui/button"
import {Loader2, MessageSquareShare, Repeat2, ScrollText} from "lucide-react"
import {SectionTabs} from "@/components/navigation/section-tabs"
import {RepostSettingsList} from "@/pages/repostpage/repost-settings-list.tsx"
import {CreateRepostSettingsDialog} from "@/pages/repostpage/create-repost-settings-dialog.tsx"
import {useGetApiV1RepostSettings} from "@/api/endpoints/repost/repost.ts"

export function RepostSettingsPage() {
    const {data, isLoading, error, refetch} = useGetApiV1RepostSettings()
    const settings = data?.items ?? []

    return (
        <div className="space-y-6">
            <div className="flex flex-wrap items-center justify-between gap-3">
                <div>
                    <h1 className="text-2xl font-bold tracking-tight">Репосты</h1>
                    <p className="text-sm text-muted-foreground mt-1">
                        Управляйте автоматическим репостом сообщений в другие каналы
                    </p>
                </div>
                <CreateRepostSettingsDialog/>
            </div>

            <SectionTabs
                items={[
                    {label: "Кампании", to: "/repost-settings", active: true, icon: Repeat2},
                    {label: "Логи", to: "/repost-logs", active: false, icon: ScrollText},
                    {label: "Комментирующий репост", to: "/comment-repost", active: false, icon: MessageSquareShare},
                ]}
            />

            {isLoading ? (
                <div className="flex items-center justify-center py-12">
                    <Loader2 className="h-8 w-8 animate-spin"/>
                    <span className="ml-2">Загрузка настроек репоста...</span>
                </div>
            ) : error ? (
                <div className="text-center py-12">
                    <p className="text-destructive mb-4">Ошибка загрузки настроек репоста</p>
                    <p className="text-sm text-muted-foreground mb-4">
                        {error?.title || "Произошла неизвестная ошибка"}
                    </p>
                    <Button onClick={() => refetch()}>Попробовать снова</Button>
                </div>
            ) : (
                <div className="grid gap-6">
                    <RepostSettingsList settings={settings}/>
                </div>
            )}
        </div>
    )
}
