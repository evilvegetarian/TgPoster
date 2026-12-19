import {Button} from "@/components/ui/button"
import {Loader2, MessageSquareShare, Repeat2, ScrollText} from "lucide-react"
import {SectionTabs} from "@/components/navigation/section-tabs"
import {CommentRepostList} from "@/pages/commentrepostpage/comment-repost-list.tsx"
import {CreateCommentRepostDialog} from "@/pages/commentrepostpage/create-comment-repost-dialog.tsx"
import {useGetApiV1CommentRepost} from "@/api/endpoints/comment-repost/comment-repost.ts"

export function CommentRepostPage() {
    const {data, isLoading, error, refetch} = useGetApiV1CommentRepost()
    const settings = data?.items ?? []

    return (
        <div className="space-y-6">
            <div className="flex flex-wrap items-center justify-between gap-3">
                <div>
                    <h1 className="text-2xl font-bold tracking-tight">Репосты</h1>
                    <p className="text-sm text-muted-foreground mt-1">
                        Автоматическое комментирование постов в отслеживаемых каналах
                    </p>
                </div>
                <CreateCommentRepostDialog/>
            </div>

            <SectionTabs
                items={[
                    {label: "Кампании", to: "/repost-settings", active: false, icon: Repeat2},
                    {label: "Логи", to: "/repost-logs", active: false, icon: ScrollText},
                    {label: "Комментирующий репост", to: "/comment-repost", active: true, icon: MessageSquareShare},
                ]}
            />

            {isLoading ? (
                <div className="flex items-center justify-center py-12">
                    <Loader2 className="h-8 w-8 animate-spin"/>
                    <span className="ml-2">Загрузка настроек комментирующего репоста...</span>
                </div>
            ) : error ? (
                <div className="text-center py-12">
                    <p className="text-destructive mb-4">Ошибка загрузки настроек</p>
                    <p className="text-sm text-muted-foreground mb-4">
                        {error?.title || "Произошла неизвестная ошибка"}
                    </p>
                    <Button onClick={() => refetch()}>Попробовать снова</Button>
                </div>
            ) : (
                <div className="grid gap-6">
                    <CommentRepostList settings={settings}/>
                </div>
            )}
        </div>
    )
}
